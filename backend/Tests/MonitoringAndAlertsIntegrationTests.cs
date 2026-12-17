using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.DTOs.Auth;
using InfrastructureControlCenter.Application.DTOs.Monitoring;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Infrastructure.Monitoring;
using InfrastructureControlCenter.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InfrastructureControlCenter.Tests;

public sealed class MonitoringAndAlertsIntegrationTests
{
    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    [Fact]
    public async Task PrometheusClient_ShouldParseTargetsScalarAndRange()
    {
        var handler = new StubHttpHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            string json = path switch
            {
                "/api/v1/targets" => """{"status":"success","data":{"activeTargets":[{"labels":{"job":"icc-backend","instance":"backend:8080"},"health":"up","lastError":""}]}}""",
                "/api/v1/query" => """{"status":"success","data":{"resultType":"vector","result":[{"value":[1734300000,"42.567"]}]}}""",
                "/api/v1/query_range" => """{"status":"success","data":{"resultType":"matrix","result":[{"values":[[1734300000,"25.1"],[1734300300,"30.4"]]}]}}""",
                _ => "{}"
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        });

        var client = new PrometheusClient(new HttpClient(handler));
        var health = await client.CheckHealthAsync("http://prometheus:9090");
        Assert.True(health.Connected);
        Assert.Equal(1, health.DiscoveredTargetsOrHosts);

        var scalar = await client.QueryScalarAsync("http://prometheus:9090", "up");
        Assert.Equal(42.57, scalar);

        var series = await client.QueryRangeAsync("http://prometheus:9090", "up", TimeSpan.FromHours(1));
        Assert.Equal(2, series.Count);
        Assert.Equal(25.1, series[0].Value);
    }

    [Fact]
    public async Task ZabbixClient_ShouldAuthenticateAndParseHostsAndTriggers()
    {
        var handler = new StubHttpHandler(req =>
        {
            var body = req.Content!.ReadAsStringAsync().Result;
            string json = body.Contains("apiinfo.version")
                ? """{"jsonrpc":"2.0","result":"7.0.0","id":1}"""
                : body.Contains("user.login")
                    ? """{"jsonrpc":"2.0","result":"zbx-session-token","id":1}"""
                    : body.Contains("host.get")
                        ? """{"jsonrpc":"2.0","result":[{"hostid":"101","host":"srv-01","name":"SRV-01","status":"0","available":"1"}],"id":1}"""
                        : """{"jsonrpc":"2.0","result":[{"triggerid":"500","description":"High CPU load","priority":"5","hosts":[{"hostid":"101","name":"SRV-01"}]}],"id":1}""";

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        });

        var client = new ZabbixClient(new HttpClient(handler));
        var status = await client.CheckConnectionAsync("http://zabbix-web:8080", "Admin", "zabbix");
        Assert.True(status.Connected);
        Assert.Equal(1, status.DiscoveredTargetsOrHosts);

        var triggers = await client.GetActiveTriggersAsync("http://zabbix-web:8080", "Admin", "zabbix");
        Assert.Single(triggers);
        Assert.Equal(AlertSeverity.Critical, triggers[0].Severity);
        Assert.Equal("SRV-01", triggers[0].Hostname);
    }

    [Fact]
    public async Task MonitoringWorkflow_ShouldEvaluateOfflineHostCreateAlertIncidentAndAcknowledge()
    {
        using var factory = new TestWebAppFactory();
        using var client = factory.CreateClient();

        // Login as superadmin
        var loginRes = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("superadmin", "Admin#ChangeMe2026!"));
        loginRes.EnsureSuccessStatusCode();
        var auth = (await loginRes.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        // Seed an offline host (> 5 minutes since last heartbeat)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Hosts.Add(new Host
            {
                OrganizationId = auth.User!.OrganizationId,
                Hostname = "PROD-LINUX-01",
                DisplayName = "PROD-LINUX-01",
                Status = HostStatus.Online,
                LastCommunicationAtUtc = DateTime.UtcNow.AddMinutes(-10)
            });
            await db.SaveChangesAsync();
        }

        // Verify seeded 8 rules exist
        var rules = await client.GetFromJsonAsync<List<MonitoringRuleDto>>("/api/v1/monitoring/rules");
        Assert.True(rules!.Count >= 8);

        // Trigger evaluation cycle
        var evalRes = await client.PostAsync("/api/v1/monitoring/evaluate-now", null);
        evalRes.EnsureSuccessStatusCode();

        // Alert and critical Incident must be created
        var alerts = await client.GetFromJsonAsync<PagedResult<AlertDto>>("/api/v1/alerts");
        Assert.NotEmpty(alerts!.Items);
        var offlineAlert = alerts.Items.First(a => a.RuleName == "Servidor desconectado");
        Assert.Equal(AlertSeverity.Critical, offlineAlert.Severity);

        var incidents = await client.GetFromJsonAsync<PagedResult<IncidentDto>>("/api/v1/incidents");
        Assert.NotEmpty(incidents!.Items);

        // Acknowledge and Resolve alert
        var ackRes = await client.PostAsync($"/api/v1/alerts/{offlineAlert.Id}/acknowledge", null);
        ackRes.EnsureSuccessStatusCode();
        var acked = (await ackRes.Content.ReadFromJsonAsync<AlertDto>())!;
        Assert.Equal(AlertStatus.Acknowledged, acked.Status);

        var resolveRes = await client.PostAsync($"/api/v1/alerts/{offlineAlert.Id}/resolve", null);
        resolveRes.EnsureSuccessStatusCode();

        // Dashboard summary & Prometheus /metrics endpoint
        var summary = await client.GetFromJsonAsync<DashboardSummaryDto>("/api/v1/monitoring/dashboard/summary");
        Assert.Equal(1, summary!.TotalServers);
        Assert.Equal(1, summary.DisconnectedServers);

        var metricsText = await client.GetStringAsync("/metrics");
        Assert.Contains("icc_hosts_total 1", metricsText);
    }
}
