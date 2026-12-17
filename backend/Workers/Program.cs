using InfrastructureControlCenter.Application.DTOs.Monitoring;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Connectors.Aws;
using InfrastructureControlCenter.Connectors.Azure;
using InfrastructureControlCenter.Connectors.HyperV;
using InfrastructureControlCenter.Connectors.Kvm;
using InfrastructureControlCenter.Connectors.Proxmox;
using InfrastructureControlCenter.Connectors.VMware;
using InfrastructureControlCenter.Domain.Connectors;
using InfrastructureControlCenter.Infrastructure.Messaging;
using InfrastructureControlCenter.Infrastructure.Monitoring;
using InfrastructureControlCenter.Infrastructure.Persistence;
using InfrastructureControlCenter.Infrastructure.Security;
using InfrastructureControlCenter.Infrastructure.Services;
using InfrastructureControlCenter.Modules.Monitoring;
using InfrastructureControlCenter.Modules.Operations;
using InfrastructureControlCenter.Modules.Virtualization;
using InfrastructureControlCenter.Security.Services;
using Microsoft.EntityFrameworkCore;

var builder = Host.CreateApplicationBuilder(args);

var connStr = PostgresConnectionStringHelper.Normalize(
    builder.Configuration.GetConnectionString("DefaultConnection"))
    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection requerida.");

builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connStr));
builder.Services.AddSingleton<ISecretProtector>(_ =>
    new AesGcmSecretProtector(builder.Configuration["Security:EncryptionKey"] ?? "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA="));
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddSingleton<IRealtimeBroadcaster, NoOpWorkerBroadcaster>();
builder.Services.AddSingleton<IOperationQueuePublisher, RabbitMqOperationPublisher>();

builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<IPrometheusClient, PrometheusClient>(c => c.Timeout = TimeSpan.FromSeconds(4));
builder.Services.AddHttpClient<IZabbixClient, ZabbixClient>(c => c.Timeout = TimeSpan.FromSeconds(4));
builder.Services.AddHttpClient<INotificationDispatcher, NotificationDispatcher>(c => c.Timeout = TimeSpan.FromSeconds(8));
builder.Services.AddHttpClient<IMonitoringService, MonitoringService>(c => c.Timeout = TimeSpan.FromSeconds(4));
builder.Services.AddHttpClient<AzureInfrastructureProvider>();
builder.Services.AddSingleton<IInfrastructureProvider>(sp => sp.GetRequiredService<AzureInfrastructureProvider>());
builder.Services.AddSingleton<IInfrastructureProvider, AwsInfrastructureProvider>();
builder.Services.AddSingleton<IInfrastructureProvider, HyperVInfrastructureProvider>();
builder.Services.AddSingleton<IInfrastructureProvider, VMwareInfrastructureProvider>();
builder.Services.AddSingleton<IInfrastructureProvider, ProxmoxInfrastructureProvider>();
builder.Services.AddSingleton<IInfrastructureProvider, KvmInfrastructureProvider>();
builder.Services.AddScoped<VirtualizationService>();
builder.Services.AddScoped<OperationExecutionService>();

builder.Services.AddHostedService<MonitoringSyncBackgroundService>();
builder.Services.AddHostedService<OperationDispatcherBackgroundService>();

await builder.Build().RunAsync();

file sealed class NoOpWorkerBroadcaster : IRealtimeBroadcaster
{
    public Task BroadcastDashboardUpdatedAsync(Guid organizationId, DashboardSummaryDto summary, CancellationToken ct = default) => Task.CompletedTask;
    public Task BroadcastAlertTriggeredAsync(Guid organizationId, AlertDto alert, CancellationToken ct = default) => Task.CompletedTask;
    public Task BroadcastIncidentUpdatedAsync(Guid organizationId, IncidentDto incident, CancellationToken ct = default) => Task.CompletedTask;
    public Task BroadcastAgentStatusChangedAsync(Guid organizationId, Guid agentId, string hostname, string status, CancellationToken ct = default) => Task.CompletedTask;
    public Task BroadcastOperationUpdatedAsync(Guid organizationId, Guid operationId, string status, string? message, CancellationToken ct = default) => Task.CompletedTask;
}
