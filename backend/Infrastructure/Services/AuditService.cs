using System.Text.Json;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Infrastructure.Persistence;

namespace InfrastructureControlCenter.Infrastructure.Services;

public sealed class AuditService(AppDbContext dbContext) : IAuditService
{
    public async Task RecordAsync(
        Guid? organizationId,
        Guid? actorUserId,
        string? actorUsername,
        string? sourceIp,
        string action,
        string entityType,
        string? entityId,
        bool succeeded,
        object? details = null,
        Guid? projectId = null,
        Guid? correlationOperationId = null,
        CancellationToken ct = default)
    {
        var log = new AuditLog
        {
            OrganizationId = organizationId,
            ActorUserId = actorUserId,
            ActorUsername = actorUsername,
            SourceIpAddress = sourceIp,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            ProjectId = projectId,
            Succeeded = succeeded,
            DetailsJson = details is null ? null : JsonSerializer.Serialize(details),
            CorrelationOperationId = correlationOperationId
        };

        dbContext.AuditLogs.Add(log);
        await dbContext.SaveChangesAsync(ct);
    }
}
