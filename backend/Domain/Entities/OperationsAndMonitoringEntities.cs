using InfrastructureControlCenter.Domain.Common;
using InfrastructureControlCenter.Domain.Enums;

namespace InfrastructureControlCenter.Domain.Entities;

public class AgentVersion : BaseEntity
{
    public string Version { get; set; } = string.Empty;
    public string Platform { get; set; } = string.Empty; // linux, windows
    public string Architecture { get; set; } = string.Empty; // x64, arm64
    public string ChecksumSha256 { get; set; } = string.Empty;
    public string Signature { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public bool IsCurrent { get; set; }
}

public class AgentToken : BaseEntity
{
    public Guid OrganizationId { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? EnvironmentId { get; set; }
    public string? GroupName { get; set; }
    public string TargetPlatform { get; set; } = "linux"; // linux, windows

    public string TokenHash { get; set; } = string.Empty;
    public Guid CreatedByUserId { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public bool IsSingleUse { get; set; } = true;
    public bool IsRevoked { get; set; }
    public DateTime? UsedAtUtc { get; set; }
}

public class AgentInstallation : SoftDeletableEntity
{
    public Guid HostId { get; set; }
    public Host Host { get; set; } = null!;

    public Guid? AgentTokenId { get; set; }
    public AgentToken? AgentToken { get; set; }

    public Guid? AgentVersionId { get; set; }
    public AgentVersion? AgentVersion { get; set; }

    public string AgentIdentifier { get; set; } = string.Empty;
    public string CredentialHash { get; set; } = string.Empty;
    public string Platform { get; set; } = string.Empty;
    public string Architecture { get; set; } = string.Empty;
    public string InstalledVersion { get; set; } = string.Empty;
    public AgentStatus Status { get; set; } = AgentStatus.Pending;
    public int HeartbeatIntervalSeconds { get; set; } = 30;
    public int MetricsIntervalSeconds { get; set; } = 60;
    public DateTime? LastHeartbeatAtUtc { get; set; }
    public string? LastErrorMessage { get; set; }
}

public class Alert : BaseEntity
{
    public Guid OrganizationId { get; set; }
    public Guid? HostId { get; set; }
    public Host? Host { get; set; }

    public string Source { get; set; } = string.Empty; // Zabbix, Prometheus, Agent, System
    public string? ExternalEventId { get; set; }
    public string RuleName { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public AlertSeverity Severity { get; set; }
    public AlertStatus Status { get; set; } = AlertStatus.Active;

    public Guid? AcknowledgedByUserId { get; set; }
    public DateTime? AcknowledgedAtUtc { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }
}

public class Incident : BaseEntity
{
    public Guid OrganizationId { get; set; }
    public Guid? AlertId { get; set; }
    public Alert? Alert { get; set; }

    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public AlertSeverity Severity { get; set; }
    public string Status { get; set; } = "Open"; // Open, Investigating, Mitigated, Resolved
    public Guid? AssignedToUserId { get; set; }
    public string? ResolutionNotes { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }
}

public class Operation : BaseEntity
{
    public Guid OrganizationId { get; set; }
    public Guid RequestedByUserId { get; set; }
    public string OperationType { get; set; } = string.Empty;
    public string TargetResourceType { get; set; } = string.Empty;
    public Guid? TargetResourceId { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public string IdempotencyKey { get; set; } = string.Empty;

    public OperationStatus Status { get; set; } = OperationStatus.Queued;
    public bool RequiresApproval { get; set; }
    public int RetryCount { get; set; }
    public int TimeoutSeconds { get; set; } = 120;
    public string? ResultMessage { get; set; }
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }

    public ICollection<Approval> Approvals { get; set; } = new List<Approval>();
}

public class Approval : BaseEntity
{
    public Guid OperationId { get; set; }
    public Operation Operation { get; set; } = null!;

    public Guid? ApproverUserId { get; set; }
    public ApprovalStatus Status { get; set; } = ApprovalStatus.Pending;
    public string? Comments { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
}

public class AuditLog : BaseEntity
{
    public Guid? OrganizationId { get; set; }
    public Guid? ActorUserId { get; set; }
    public string? ActorUsername { get; set; }
    public string? SourceIpAddress { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string? EntityId { get; set; }
    public Guid? ProjectId { get; set; }
    public bool Succeeded { get; set; } = true;
    public string? DetailsJson { get; set; }
    public Guid? CorrelationOperationId { get; set; }
}

public class NotificationChannel : SoftDeletableEntity
{
    public Guid OrganizationId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ChannelType { get; set; } = string.Empty; // Email, Telegram
    public string EncryptedConfigurationJson { get; set; } = "{}";
    public bool IsEnabled { get; set; } = true;
}

public class NotificationHistory : BaseEntity
{
    public Guid NotificationChannelId { get; set; }
    public NotificationChannel NotificationChannel { get; set; } = null!;

    public Guid? AlertId { get; set; }
    public string Recipient { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public bool Succeeded { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime SentAtUtc { get; set; } = DateTime.UtcNow;
}

public class MonitoringRule : SoftDeletableEntity
{
    public Guid OrganizationId { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? EnvironmentId { get; set; }
    public Guid? HostId { get; set; }
    public string? GroupName { get; set; }

    public string Name { get; set; } = string.Empty;
    public string MetricKey { get; set; } = string.Empty; // cpu_usage, ram_usage, disk_usage, heartbeat_offline_minutes, service_down, ssl_expiry_days, docker_stopped, iis_down
    public string Operator { get; set; } = ">"; // >, >=, <, ==
    public double ThresholdValue { get; set; }
    public AlertSeverity Severity { get; set; } = AlertSeverity.High;
    public bool IsEnabled { get; set; } = true;
}
