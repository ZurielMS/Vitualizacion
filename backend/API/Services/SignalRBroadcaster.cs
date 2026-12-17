using InfrastructureControlCenter.API.Hubs;
using InfrastructureControlCenter.Application.DTOs.Monitoring;
using InfrastructureControlCenter.Application.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace InfrastructureControlCenter.API.Services;

public sealed class SignalRBroadcaster(IHubContext<InfrastructureHub> hub) : IRealtimeBroadcaster
{
    public Task BroadcastDashboardUpdatedAsync(Guid organizationId, DashboardSummaryDto summary, CancellationToken ct = default)
        => hub.Clients.Group($"org:{organizationId}").SendAsync("DashboardUpdated", summary, ct);

    public Task BroadcastAlertTriggeredAsync(Guid organizationId, AlertDto alert, CancellationToken ct = default)
        => hub.Clients.Group($"org:{organizationId}").SendAsync("AlertTriggered", alert, ct);

    public Task BroadcastIncidentUpdatedAsync(Guid organizationId, IncidentDto incident, CancellationToken ct = default)
        => hub.Clients.Group($"org:{organizationId}").SendAsync("IncidentUpdated", incident, ct);

    public Task BroadcastAgentStatusChangedAsync(Guid organizationId, Guid agentId, string hostname, string status, CancellationToken ct = default)
        => hub.Clients.Group($"org:{organizationId}").SendAsync("AgentStatusChanged", new { agentId, hostname, status, utc = DateTime.UtcNow }, ct);

    public Task BroadcastOperationUpdatedAsync(Guid organizationId, Guid operationId, string status, string? message, CancellationToken ct = default)
        => hub.Clients.Group($"org:{organizationId}").SendAsync("OperationUpdated", new { operationId, status, message, utc = DateTime.UtcNow }, ct);
}
