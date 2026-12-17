using System.Net;
using System.Text;
using System.Threading.RateLimiting;
using InfrastructureControlCenter.API.Hubs;
using InfrastructureControlCenter.API.Services;
using InfrastructureControlCenter.Application.Common;
using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Connectors.Aws;
using InfrastructureControlCenter.Connectors.Azure;
using InfrastructureControlCenter.Connectors.Docker;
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
using InfrastructureControlCenter.Modules.Agents;
using InfrastructureControlCenter.Modules.Monitoring;
using InfrastructureControlCenter.Modules.Operations;
using InfrastructureControlCenter.Modules.Virtualization;
using InfrastructureControlCenter.Security.Authorization;
using InfrastructureControlCenter.Security.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// Configuration bindings
var securitySection = builder.Configuration.GetSection("Security");
builder.Services.Configure<SecurityOptions>(securitySection);
var secOpts = securitySection.Get<SecurityOptions>() ?? new SecurityOptions();

if (string.IsNullOrWhiteSpace(secOpts.JwtSecret) || secOpts.JwtSecret.Length < 32)
    throw new InvalidOperationException("Security:JwtSecret debe tener al menos 32 caracteres.");

// Database
var connectionString = PostgresConnectionStringHelper.Normalize(
    builder.Configuration.GetConnectionString("DefaultConnection"));
builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (!string.IsNullOrWhiteSpace(connectionString))
    {
        options.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName));
    }
});

// Core Security & Application Services
builder.Services.AddSingleton<IPasswordHasher, Argon2PasswordHasher>();
builder.Services.AddSingleton<ISecretProtector>(_ => new AesGcmSecretProtector(secOpts.EncryptionKey));
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services.AddSingleton<ITwoFactorService, TotpTwoFactorService>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<IResourceAuthorizationService, ResourceAuthorizationService>();

// Phase 2 Monitoring, Alerting, Notifications & SignalR Worker
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<IPrometheusClient, PrometheusClient>(c => c.Timeout = TimeSpan.FromSeconds(4));
builder.Services.AddHttpClient<IZabbixClient, ZabbixClient>(c => c.Timeout = TimeSpan.FromSeconds(4));
builder.Services.AddHttpClient<INotificationDispatcher, NotificationDispatcher>(c => c.Timeout = TimeSpan.FromSeconds(8));
builder.Services.AddHttpClient<IMonitoringService, MonitoringService>(c => c.Timeout = TimeSpan.FromSeconds(4));
builder.Services.AddSingleton<IRealtimeBroadcaster, SignalRBroadcaster>();
builder.Services.AddSingleton<IOperationQueuePublisher, RabbitMqOperationPublisher>();
builder.Services.AddScoped<AgentManagementService>();
builder.Services.AddHttpClient<AzureInfrastructureProvider>(c => c.Timeout = TimeSpan.FromSeconds(25));
builder.Services.AddSingleton<IInfrastructureProvider>(sp => sp.GetRequiredService<AzureInfrastructureProvider>());
builder.Services.AddSingleton<IInfrastructureProvider, AwsInfrastructureProvider>();
builder.Services.AddSingleton<IInfrastructureProvider, HyperVInfrastructureProvider>();
builder.Services.AddSingleton<IInfrastructureProvider, VMwareInfrastructureProvider>();
builder.Services.AddSingleton<IInfrastructureProvider, ProxmoxInfrastructureProvider>();
builder.Services.AddSingleton<IInfrastructureProvider, KvmInfrastructureProvider>();
builder.Services.AddSingleton<DockerEngineClient>();
builder.Services.AddScoped<VirtualizationService>();
builder.Services.AddScoped<OperationExecutionService>();
builder.Services.AddHostedService<MonitoringSyncBackgroundService>();
builder.Services.AddHostedService<OperationDispatcherBackgroundService>();

// Authorization (Dynamic RBAC Policies + Resource Scopes)
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();

// Authentication (JWT Bearer + SignalR query token support)
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = secOpts.JwtIssuer,
            ValidateAudience = true,
            ValidAudience = secOpts.JwtAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secOpts.JwtSecret)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(15)
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

// CORS: permite orígenes configurados, wildcard '*' o acceso por cualquier IP directa (LAN, VPN, nube) / localhost
var allowedOrigins = secOpts.AllowedOrigins
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .ToHashSet(StringComparer.OrdinalIgnoreCase);

builder.Services.AddCors(options =>
{
    options.AddPolicy("SpaCors", policy =>
    {
        policy.SetIsOriginAllowed(origin =>
            {
                if (allowedOrigins.Contains("*") || allowedOrigins.Contains(origin))
                    return true;
                if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
                    return false;
                return string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)
                    || IPAddress.TryParse(uri.Host, out _);
            })
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

// Rate Limiting
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("auth", limiter =>
    {
        limiter.PermitLimit = 20;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });
});

builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Infrastructure Control Center API",
        Version = "v1",
        Description = "API REST empresarial para monitoreo, inventario, RBAC y gestión de infraestructura 24/7."
    });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// Support Nginx / Render / Cloudflare / cloud load-balancer forwarded headers (HTTPS & real client IP)
var forwardedOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
forwardedOptions.KnownNetworks.Clear();
forwardedOptions.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedOptions);

// Global safe exception handler
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(
            new ApiErrorResponse("INTERNAL_ERROR", "Ha ocurrido un error interno procesando la solicitud."));
    });
});

// Security Headers
app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseHsts();
}

app.UseCors("SpaCors");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<InfrastructureHub>("/hubs/infrastructure");

// Initialize database migrations & seed
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
    var seedSection = builder.Configuration.GetSection("Seed");
    var seedOpts = new SeedOptions(
        seedSection["AdminEmail"] ?? "admin@infracontrol.local",
        seedSection["AdminUsername"] ?? "superadmin",
        seedSection["AdminPassword"] ?? "Admin#ChangeMe2026!");

    if (db.Database.IsNpgsql())
    {
        await db.Database.MigrateAsync();
    }
    else
    {
        await db.Database.EnsureCreatedAsync();
    }

    await DatabaseSeeder.SeedAsync(db, hasher, seedOpts);
}

app.Run();

public partial class Program;
