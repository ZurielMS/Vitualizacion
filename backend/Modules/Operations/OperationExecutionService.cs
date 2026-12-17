using System.Text;
using System.Text.Json;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Infrastructure.Messaging;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Modules.Virtualization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace InfrastructureControlCenter.Modules.Operations;

public sealed class OperationExecutionService(
    AppDbContext db,
    VirtualizationService virtService,
    IMonitoringService monitoringService,
    IAuditService auditService,
    IRealtimeBroadcaster broadcaster)
{
    public async Task ExecuteByIdAsync(Guid operationId, CancellationToken ct = default)
    {
        var op = await db.Operations.FirstOrDefaultAsync(o => o.Id == operationId, ct);
        if (op is null) return;

        // Idempotency guard: never re-run terminal or unapproved operations
        if (op.Status is OperationStatus.Succeeded or OperationStatus.Cancelled or OperationStatus.Rejected or OperationStatus.PendingApproval)
            return;

        // Agent & Hyper-V/KVM outbound gateway operations are polled by their respective agents/gateways
        if (op.OperationType.StartsWith("agent.", StringComparison.OrdinalIgnoreCase))
            return;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(op.TimeoutSeconds, 10, 600)));

        op.Status = OperationStatus.Running;
        op.StartedAtUtc ??= DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        const int maxRetries = 2;
        while (true)
        {
            try
            {
                if (op.OperationType == "monitoring.evaluate")
                {
                    await monitoringService.EvaluateCycleAsync(timeoutCts.Token);
                    op.ResultMessage = "Evaluación manual 24/7 completada.";
                }
                else if (op.OperationType == "system.healthcheck")
                {
                    var canConnect = await db.Database.CanConnectAsync(timeoutCts.Token);
                    op.ResultMessage = canConnect ? "PostgreSQL y Worker operativos." : "Base de datos inaccesible.";
                }
                else if (op.OperationType.StartsWith("vm.", StringComparison.OrdinalIgnoreCase) && op.TargetResourceId.HasValue)
                {
                    var vm = await db.VirtualMachines
                        .Include(v => v.Host)
                            .ThenInclude(h => h.Connection)
                        .FirstOrDefaultAsync(v => v.Id == op.TargetResourceId.Value, timeoutCts.Token);

                    if (vm is not null && vm.ProviderCode is not ("hyperv" or "kvm"))
                    {
                        var act = op.OperationType["vm.".Length..];
                        var capitalized = char.ToUpperInvariant(act[0]) + act[1..];
                        var inner = await virtService.ExecuteOrQueueVmOperationAsync(
                            op.OrganizationId, op.RequestedByUserId, vm, capitalized, null, timeoutCts.Token);
                        op.ResultMessage = inner.ResultMessage;
                        if (inner.Status == OperationStatus.Failed)
                            throw new InvalidOperationException(inner.ResultMessage ?? "Fallo ejecutando operación VM.");
                    }
                    else
                    {
                        // Leave Queued for Hyper-V / KVM gateway polling
                        op.Status = OperationStatus.Queued;
                        await db.SaveChangesAsync(ct);
                        return;
                    }
                }
                else
                {
                    op.ResultMessage = $"Operación '{op.OperationType}' procesada por Worker.";
                }

                op.Status = OperationStatus.Succeeded;
                op.CompletedAtUtc = DateTime.UtcNow;
                break;
            }
            catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                op.Status = OperationStatus.TimedOut;
                op.ResultMessage = $"Operación excedió el timeout de {op.TimeoutSeconds}s.";
                op.CompletedAtUtc = DateTime.UtcNow;
                break;
            }
            catch (Exception ex) when (op.RetryCount < maxRetries)
            {
                op.RetryCount++;
                op.ResultMessage = $"Reintento {op.RetryCount}/{maxRetries}: {ex.Message}";
                await db.SaveChangesAsync(ct);
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
            catch (Exception ex)
            {
                op.Status = OperationStatus.Failed;
                op.ResultMessage = ex.Message;
                op.CompletedAtUtc = DateTime.UtcNow;
                break;
            }
        }

        await db.SaveChangesAsync(ct);
        await auditService.RecordAsync(op.OrganizationId, op.RequestedByUserId, "worker",
            null, $"operations.{op.Status.ToString().ToLowerInvariant()}", nameof(Operation),
            op.Id.ToString(), op.Status == OperationStatus.Succeeded,
            new { op.OperationType, op.RetryCount, op.ResultMessage }, correlationOperationId: op.Id, ct: ct);

        await broadcaster.BroadcastOperationUpdatedAsync(op.OrganizationId, op.Id, op.Status.ToString(), op.ResultMessage, ct);
    }
}

public sealed class OperationDispatcherBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOperationQueuePublisher publisher,
    IConfiguration configuration,
    ILogger<OperationDispatcherBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var fallbackTask = ProcessFallbackQueueAsync(stoppingToken);
        var rabbitTask = ProcessRabbitMqAsync(stoppingToken);
        await Task.WhenAll(fallbackTask, rabbitTask);
    }

    private async Task ProcessFallbackQueueAsync(CancellationToken ct)
    {
        if (publisher is not RabbitMqOperationPublisher rmqPub) return;

        await foreach (var opId in rmqPub.FallbackReader.ReadAllAsync(ct))
        {
            await DispatchScopeAsync(opId, ct);
        }
    }

    private async Task ProcessRabbitMqAsync(CancellationToken ct)
    {
        var host = configuration["RabbitMQ:Host"];
        if (string.IsNullOrWhiteSpace(host)) return;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var factory = new ConnectionFactory
                {
                    HostName = host,
                    Port = int.TryParse(configuration["RabbitMQ:Port"], out var p) ? p : 5672,
                    UserName = configuration["RabbitMQ:Username"] ?? "guest",
                    Password = configuration["RabbitMQ:Password"] ?? "guest",
                    DispatchConsumersAsync = true
                };

                using var connection = factory.CreateConnection();
                using var channel = connection.CreateModel();
                var queueName = configuration["RabbitMQ:QueueName"] ?? "icc.operations";
                channel.QueueDeclare(queue: queueName, durable: true, exclusive: false, autoDelete: false, arguments: null);
                channel.BasicQos(0, 4, false);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.Received += async (_, ea) =>
                {
                    try
                    {
                        var json = Encoding.UTF8.GetString(ea.Body.ToArray());
                        using var doc = JsonDocument.Parse(json);
                        if (doc.RootElement.TryGetProperty("operationId", out var idProp) &&
                            Guid.TryParse(idProp.GetString(), out var opId))
                        {
                            await DispatchScopeAsync(opId, ct);
                        }
                        channel.BasicAck(ea.DeliveryTag, false);
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Error procesando mensaje de RabbitMQ.");
                        channel.BasicNack(ea.DeliveryTag, false, requeue: false);
                    }
                };

                channel.BasicConsume(queue: queueName, autoAck: false, consumer: consumer);
                while (!ct.IsCancellationRequested && connection.IsOpen)
                    await Task.Delay(TimeSpan.FromSeconds(5), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Esperando conexión RabbitMQ en {Host}...", host);
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
            }
        }
    }

    private async Task DispatchScopeAsync(Guid operationId, CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var executor = scope.ServiceProvider.GetRequiredService<OperationExecutionService>();
            await executor.ExecuteByIdAsync(operationId, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error ejecutando operación {OperationId}", operationId);
        }
    }
}
