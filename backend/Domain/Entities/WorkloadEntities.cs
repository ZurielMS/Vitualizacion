using InfrastructureControlCenter.Domain.Common;

namespace InfrastructureControlCenter.Domain.Entities;

public class Application : BaseEntity
{
    public Guid HostId { get; set; }
    public Host Host { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string? Version { get; set; }
    public string Category { get; set; } = string.Empty; // Role, Feature, WebServer, Runtime
    public string? Status { get; set; }
}

public class InstalledPackage : BaseEntity
{
    public Guid HostId { get; set; }
    public Host Host { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string? PublisherOrManager { get; set; }
    public DateTime? InstalledDateUtc { get; set; }
}

public class ServiceEntity : BaseEntity
{
    public Guid HostId { get; set; }
    public Host Host { get; set; } = null!;

    public string ServiceName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string StartupType { get; set; } = string.Empty;
    public string? DependenciesJson { get; set; }
}

public class IISSite : BaseEntity
{
    public Guid HostId { get; set; }
    public Host Host { get; set; } = null!;

    public string SiteName { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string PhysicalPath { get; set; } = string.Empty;
    public string BindingsJson { get; set; } = "[]";
    public string? AppPoolName { get; set; }
    public string? SslThumbprint { get; set; }
    public DateTime? SslExpiresAtUtc { get; set; }
}

public class IISApplicationPool : BaseEntity
{
    public Guid HostId { get; set; }
    public Host Host { get; set; } = null!;

    public string PoolName { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string? ManagedRuntimeVersion { get; set; }
    public string? PipelineMode { get; set; }
    public string? IdentityType { get; set; }
}

public class DockerContainer : BaseEntity
{
    public Guid HostId { get; set; }
    public Host Host { get; set; } = null!;

    public string ContainerId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Image { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string? PortsJson { get; set; }
    public string? VolumesJson { get; set; }
    public string? NetworksJson { get; set; }
    public int RestartCount { get; set; }
    public DateTime? ContainerCreatedAtUtc { get; set; }
}

public class InventorySnapshot : BaseEntity
{
    public Guid HostId { get; set; }
    public Host Host { get; set; } = null!;

    public DateTime CapturedAtUtc { get; set; } = DateTime.UtcNow;
    public string SnapshotJson { get; set; } = "{}";
    public string ChecksumSha256 { get; set; } = string.Empty;
}
