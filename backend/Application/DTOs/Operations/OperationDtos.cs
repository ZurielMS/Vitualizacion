namespace InfrastructureControlCenter.Application.DTOs.Operations;

public sealed record OperationItemDto(
    Guid Id,
    string OperationType,
    string TargetResourceType,
    Guid? TargetResourceId,
    string IdempotencyKey,
    string Status,
    bool RequiresApproval,
    int RetryCount,
    int TimeoutSeconds,
    string? ResultMessage,
    string? RequestedByUsername,
    string? ApprovalStatus,
    string? ApprovedByUsername,
    DateTime CreatedAtUtc,
    DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record CreateOperationRequest(
    string OperationType,
    string TargetResourceType,
    Guid? TargetResourceId,
    string PayloadJson,
    string? IdempotencyKey,
    bool RequiresApproval = false,
    int TimeoutSeconds = 120);

public sealed record ApprovalDecisionRequest(string? Comments);

public sealed record ReportPreviewResponse(
    string ReportType,
    DateTime GeneratedAtUtc,
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyDictionary<string, string>> Rows);
