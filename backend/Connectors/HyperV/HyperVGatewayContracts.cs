using InfrastructureControlCenter.Domain.Connectors;

namespace InfrastructureControlCenter.Connectors.HyperV;

public sealed record HyperVGatewayCredentials(
    string GatewayIdentifier,
    string TokenHash);

public sealed record HyperVSyncPayload(
    string GatewayIdentifier,
    HostInfo Host,
    IReadOnlyList<VirtualMachineInfo> VirtualMachines,
    IReadOnlyList<VirtualDiskInfo> VirtualDisks,
    IReadOnlyList<VirtualNetworkInfo> VirtualSwitches,
    IReadOnlyDictionary<string, IReadOnlyList<SnapshotInfo>> CheckpointsByVmId);

public sealed record HyperVGatewayCommandDto(
    Guid OperationId,
    string Action, // Start, Stop, Restart, CreateVm, Resize, Delete, CreateCheckpoint, RestoreCheckpoint, DeleteCheckpoint
    string TargetVmId,
    string PayloadJson);

public sealed record HyperVGatewayCommandResultRequest(
    bool Succeeded,
    string Message);
