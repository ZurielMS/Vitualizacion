using InfrastructureControlCenter.Domain.Common;
using InfrastructureControlCenter.Domain.Enums;

namespace InfrastructureControlCenter.Domain.Entities;

public class Provider : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public bool IsSupported { get; set; } = true;

    public ICollection<Connection> Connections { get; set; } = new List<Connection>();
}

public class Connection : SoftDeletableEntity
{
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public Guid ProviderId { get; set; }
    public Provider Provider { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string Endpoint { get; set; } = string.Empty;
    public string EncryptedCredentialsJson { get; set; } = string.Empty;
    public string? RegionOrDatacenter { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTime? LastSyncAtUtc { get; set; }
    public string? LastError { get; set; }

    public ICollection<Host> Hosts { get; set; } = new List<Host>();
}

public class Host : SoftDeletableEntity
{
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public Guid? ProjectId { get; set; }
    public Project? Project { get; set; }

    public Guid? EnvironmentId { get; set; }
    public EnvironmentEntity? Environment { get; set; }

    public Guid? ConnectionId { get; set; }
    public Connection? Connection { get; set; }

    public string Hostname { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string HostType { get; set; } = "Server"; // Physical, Hypervisor, Server, Gateway
    public string? IpAddress { get; set; }
    public string? GroupName { get; set; }
    public string? Location { get; set; }
    public string? TagsJson { get; set; }
    public string? ResponsibleOwner { get; set; }

    public string? CpuModel { get; set; }
    public int? CpuCores { get; set; }
    public int? CpuThreads { get; set; }
    public long? TotalMemoryMb { get; set; }

    public HostStatus Status { get; set; } = HostStatus.Unknown;
    public DateTime? LastCommunicationAtUtc { get; set; }

    public OperatingSystemInfo? OperatingSystem { get; set; }
    public AgentInstallation? AgentInstallation { get; set; }
    public ICollection<VirtualMachine> VirtualMachines { get; set; } = new List<VirtualMachine>();
    public ICollection<Disk> Disks { get; set; } = new List<Disk>();
    public ICollection<NetworkInterface> NetworkInterfaces { get; set; } = new List<NetworkInterface>();
    public ICollection<Application> Applications { get; set; } = new List<Application>();
    public ICollection<InstalledPackage> InstalledPackages { get; set; } = new List<InstalledPackage>();
    public ICollection<ServiceEntity> Services { get; set; } = new List<ServiceEntity>();
    public ICollection<IISSite> IISSites { get; set; } = new List<IISSite>();
    public ICollection<IISApplicationPool> IISApplicationPools { get; set; } = new List<IISApplicationPool>();
    public ICollection<DockerContainer> DockerContainers { get; set; } = new List<DockerContainer>();
    public ICollection<InventorySnapshot> InventorySnapshots { get; set; } = new List<InventorySnapshot>();
}

public class VirtualMachine : SoftDeletableEntity
{
    public Guid HostId { get; set; }
    public Host Host { get; set; } = null!;

    public string ExternalId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ProviderCode { get; set; } = string.Empty;
    public VmPowerState PowerState { get; set; } = VmPowerState.Unknown;
    public int CpuCores { get; set; }
    public long MemoryMb { get; set; }
    public string? OsName { get; set; }
    public string? IpAddress { get; set; }
    public string? ResourceGroup { get; set; }

    public ICollection<Disk> Disks { get; set; } = new List<Disk>();
}

public class OperatingSystemInfo : BaseEntity
{
    public Guid HostId { get; set; }
    public Host Host { get; set; } = null!;

    public string Family { get; set; } = string.Empty; // Windows, Linux
    public string DistributionOrEdition { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string? BuildOrKernel { get; set; }
    public string Architecture { get; set; } = "x64";
    public string? DomainOrWorkgroup { get; set; }
}

public class Disk : BaseEntity
{
    public Guid? HostId { get; set; }
    public Host? Host { get; set; }

    public Guid? VirtualMachineId { get; set; }
    public VirtualMachine? VirtualMachine { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? MountPoint { get; set; }
    public string? FileSystem { get; set; }
    public string DiskType { get; set; } = "Physical"; // Physical, Virtual, VHDX, Partition
    public long CapacityBytes { get; set; }
    public long UsedBytes { get; set; }
}

public class NetworkInterface : BaseEntity
{
    public Guid HostId { get; set; }
    public Host Host { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string? IpAddress { get; set; }
    public string? SubnetMask { get; set; }
    public string? Gateway { get; set; }
    public string? MacAddress { get; set; }
    public long? SpeedMbps { get; set; }
    public string? VirtualNetworkName { get; set; }
    public int? VlanId { get; set; }
    public bool IsUp { get; set; }
}
