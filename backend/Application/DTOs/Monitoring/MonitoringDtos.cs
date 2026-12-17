using InfrastructureControlCenter.Domain.Enums;

namespace InfrastructureControlCenter.Application.DTOs.Monitoring;

public sealed record DashboardSummaryDto(
    int TotalServers,
    int TotalVirtualMachines,
    int VirtualizationHosts,
    int RunningMachines,
    int StoppedMachines,
    int DisconnectedServers,
    int CriticalServers,
    int WindowsServers,
    int LinuxServers,
    int DockerContainers,
    int IisSites,
    double? GlobalCpuPercent,
    double? GlobalRamPercent,
    long TotalStorageBytes,
    long UsedStorageBytes,
    double? NetworkTrafficMbps,
    double AvailabilityPercent,
    int ActiveAlerts,
    int CriticalIncidents,
    bool PrometheusConnected,
    bool ZabbixConnected,
    string? MonitoringNote,
    DateTime GeneratedAtUtc);

public sealed record TimeSeriesPointDto(string TimestampUtc, double Value);

public sealed record DashboardChartsDto(
    bool HasLiveMetrics,
    string Source,
    IReadOnlyList<TimeSeriesPointDto> CpuHistory,
    IReadOnlyList<TimeSeriesPointDto> RamHistory,
    IReadOnlyList<TimeSeriesPointDto> DiskHistory,
    IReadOnlyList<TimeSeriesPointDto> NetworkHistory,
    IReadOnlyList<TimeSeriesPointDto> AvailabilityHistory,
    IReadOnlyList<SeverityCountDto> IncidentsBySeverity);

public sealed record SeverityCountDto(string Severity, int Count);

public sealed record MonitoringEngineStatusDto(
    string Engine, // Zabbix, Prometheus, Grafana
    bool Configured,
    bool Connected,
    string Endpoint,
    string Message,
    int DiscoveredTargetsOrHosts,
    DateTime CheckedAtUtc);

public sealed record SaveMonitoringConfigRequest(
    string Engine, // zabbix | prometheus | grafana
    string Endpoint,
    string? Username,
    string? SecretOrToken);

public sealed record PrometheusTargetDto(
    string Job,
    string Instance,
    string Health,
    string? LastError);

public sealed record ZabbixHostSummaryDto(
    string HostId,
    string Host,
    string Name,
    string Status,
    string Available);

public sealed record MonitoringRuleDto(
    Guid Id,
    Guid? ProjectId,
    Guid? EnvironmentId,
    Guid? HostId,
    string? GroupName,
    string Name,
    string MetricKey,
    string Operator,
    double ThresholdValue,
    AlertSeverity Severity,
    bool IsEnabled);

public sealed record SaveMonitoringRuleRequest(
    Guid? ProjectId,
    Guid? EnvironmentId,
    Guid? HostId,
    string? GroupName,
    string Name,
    string MetricKey,
    string Operator,
    double ThresholdValue,
    AlertSeverity Severity,
    bool IsEnabled);

public sealed record AlertDto(
    Guid Id,
    Guid? HostId,
    string? Hostname,
    string Source,
    string RuleName,
    string Message,
    AlertSeverity Severity,
    AlertStatus Status,
    DateTime CreatedAtUtc,
    DateTime? AcknowledgedAtUtc,
    DateTime? ResolvedAtUtc);

public sealed record IncidentDto(
    Guid Id,
    Guid? AlertId,
    string Title,
    string Description,
    AlertSeverity Severity,
    string Status,
    Guid? AssignedToUserId,
    string? AssignedToUsername,
    string? ResolutionNotes,
    DateTime CreatedAtUtc,
    DateTime? ResolvedAtUtc);

public sealed record UpdateIncidentRequest(
    string Status,
    Guid? AssignedToUserId,
    string? ResolutionNotes);

public sealed record NotificationChannelDto(
    Guid Id,
    string Name,
    string ChannelType, // Email | Telegram
    bool IsEnabled,
    string MaskedConfig,
    DateTime CreatedAtUtc);

public sealed record SaveNotificationChannelRequest(
    string Name,
    string ChannelType, // Email | Telegram
    bool IsEnabled,
    string? SmtpHost,
    int? SmtpPort,
    bool? SmtpUseSsl,
    string? SmtpUsername,
    string? SmtpPassword,
    string? FromEmail,
    string? ToEmail,
    string? TelegramBotToken,
    string? TelegramChatId);

public sealed record NotificationHistoryDto(
    Guid Id,
    Guid NotificationChannelId,
    string ChannelName,
    Guid? AlertId,
    string Recipient,
    string Subject,
    bool Succeeded,
    string? ErrorMessage,
    DateTime SentAtUtc);
