namespace InfrastructureControlCenter.Domain.Enums;

public enum ResourceScopeType
{
    Global = 0,
    Organization = 1,
    Project = 2,
    Environment = 3,
    Group = 4,
    Host = 5,
    Server = 6,
    VirtualMachine = 7,
    Resource = 8,
    Module = 9
}

public enum ScopeAccessEffect
{
    Allow = 0,
    Deny = 1
}

public enum HostStatus
{
    Unknown = 0,
    Online = 1,
    Offline = 2,
    Warning = 3,
    Critical = 4,
    Maintenance = 5
}

public enum VmPowerState
{
    Unknown = 0,
    Running = 1,
    Stopped = 2,
    Paused = 3,
    Suspended = 4,
    Deallocated = 5
}

public enum AgentStatus
{
    Pending = 0,
    Installing = 1,
    Active = 2,
    Disconnected = 3,
    Error = 4,
    Revoked = 5,
    Updating = 6
}

public enum AlertSeverity
{
    Info = 0,
    Low = 1,
    Medium = 2,
    High = 3,
    Critical = 4
}

public enum AlertStatus
{
    Active = 0,
    Acknowledged = 1,
    Resolved = 2
}

public enum OperationStatus
{
    PendingApproval = 0,
    Queued = 1,
    Running = 2,
    Succeeded = 3,
    Failed = 4,
    TimedOut = 5,
    Cancelled = 6,
    Rejected = 7
}

public enum ApprovalStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Expired = 3
}
