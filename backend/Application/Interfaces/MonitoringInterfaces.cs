using InfrastructureControlCenter.Application.DTOs.Monitoring;
using InfrastructureControlCenter.Domain.Entities;

namespace InfrastructureControlCenter.Application.Interfaces;

public interface IPrometheusClient
{
    Task<MonitoringEngineStatusDto> CheckHealthAsync(string endpoint, CancellationToken ct = default);
    Task<double?> QueryScalarAsync(string endpoint, string promQl, CancellationToken ct = default);
    Task<IReadOnlyList<TimeSeriesPointDto>> QueryRangeAsync(string endpoint, string promQl, TimeSpan window, string step = "5m", CancellationToken ct = default);
    Task<IReadOnlyList<PrometheusTargetDto>> GetTargetsAsync(string endpoint, CancellationToken ct = default);
}

public interface IZabbixClient
{
    Task<MonitoringEngineStatusDto> CheckConnectionAsync(string endpoint, string? username, string? secretOrToken, CancellationToken ct = default);
    Task<IReadOnlyList<ZabbixHostSummaryDto>> GetHostsAsync(string endpoint, string? username, string? secretOrToken, CancellationToken ct = default);
    Task<IReadOnlyList<AlertDto>> GetActiveTriggersAsync(string endpoint, string? username, string? secretOrToken, CancellationToken ct = default);
}

public interface INotificationDispatcher
{
    Task DispatchAlertAsync(Guid organizationId, Alert alert, CancellationToken ct = default);
    Task<(bool Succeeded, string Message)> SendTestAsync(NotificationChannel channel, string testRecipient, CancellationToken ct = default);
}

public interface IMonitoringService
{
    Task<DashboardSummaryDto> GetDashboardSummaryAsync(Guid organizationId, Guid? projectId, Guid? environmentId, string? provider, string? group, CancellationToken ct = default);
    Task<DashboardChartsDto> GetDashboardChartsAsync(Guid organizationId, int hours, CancellationToken ct = default);
    Task<IReadOnlyList<MonitoringEngineStatusDto>> GetEnginesStatusAsync(Guid organizationId, CancellationToken ct = default);
    Task<MonitoringEngineStatusDto> SaveEngineConnectionAsync(Guid organizationId, SaveMonitoringConfigRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<PrometheusTargetDto>> GetPrometheusTargetsAsync(Guid organizationId, CancellationToken ct = default);
    Task<IReadOnlyList<ZabbixHostSummaryDto>> GetZabbixHostsAsync(Guid organizationId, CancellationToken ct = default);
    Task EvaluateCycleAsync(CancellationToken ct = default);
}

public interface IRealtimeBroadcaster
{
    Task BroadcastDashboardUpdatedAsync(Guid organizationId, DashboardSummaryDto summary, CancellationToken ct = default);
    Task BroadcastAlertTriggeredAsync(Guid organizationId, AlertDto alert, CancellationToken ct = default);
    Task BroadcastIncidentUpdatedAsync(Guid organizationId, IncidentDto incident, CancellationToken ct = default);
    Task BroadcastAgentStatusChangedAsync(Guid organizationId, Guid agentId, string hostname, string status, CancellationToken ct = default);
    Task BroadcastOperationUpdatedAsync(Guid organizationId, Guid operationId, string status, string? message, CancellationToken ct = default);
}

public interface IOperationQueuePublisher
{
    Task PublishOperationAsync(Guid operationId, CancellationToken ct = default);
}
