using System.Linq.Expressions;
using InfrastructureControlCenter.Domain.Common;
using InfrastructureControlCenter.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<EnvironmentEntity> Environments => Set<EnvironmentEntity>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<ResourceScope> ResourceScopes => Set<ResourceScope>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    public DbSet<Provider> Providers => Set<Provider>();
    public DbSet<Connection> Connections => Set<Connection>();
    public DbSet<Host> Hosts => Set<Host>();
    public DbSet<VirtualMachine> VirtualMachines => Set<VirtualMachine>();
    public DbSet<OperatingSystemInfo> OperatingSystems => Set<OperatingSystemInfo>();
    public DbSet<Disk> Disks => Set<Disk>();
    public DbSet<NetworkInterface> NetworkInterfaces => Set<NetworkInterface>();

    public DbSet<Domain.Entities.Application> Applications => Set<Domain.Entities.Application>();
    public DbSet<InstalledPackage> InstalledPackages => Set<InstalledPackage>();
    public DbSet<ServiceEntity> Services => Set<ServiceEntity>();
    public DbSet<IISSite> IISSites => Set<IISSite>();
    public DbSet<IISApplicationPool> IISApplicationPools => Set<IISApplicationPool>();
    public DbSet<DockerContainer> DockerContainers => Set<DockerContainer>();
    public DbSet<InventorySnapshot> InventorySnapshots => Set<InventorySnapshot>();

    public DbSet<AgentInstallation> AgentInstallations => Set<AgentInstallation>();
    public DbSet<AgentToken> AgentTokens => Set<AgentToken>();
    public DbSet<AgentVersion> AgentVersions => Set<AgentVersion>();

    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<Operation> Operations => Set<Operation>();
    public DbSet<Approval> Approvals => Set<Approval>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<NotificationChannel> NotificationChannels => Set<NotificationChannel>();
    public DbSet<NotificationHistory> NotificationHistory => Set<NotificationHistory>();
    public DbSet<MonitoringRule> MonitoringRules => Set<MonitoringRule>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Organization>(b =>
        {
            b.ToTable("Organizations");
            b.HasIndex(x => x.Slug).IsUnique();
            b.Property(x => x.Name).HasMaxLength(150).IsRequired();
            b.Property(x => x.Slug).HasMaxLength(100).IsRequired();
        });

        modelBuilder.Entity<Project>(b =>
        {
            b.ToTable("Projects");
            b.HasIndex(x => new { x.OrganizationId, x.Code }).IsUnique();
            b.Property(x => x.Name).HasMaxLength(150).IsRequired();
            b.Property(x => x.Code).HasMaxLength(64).IsRequired();
            b.HasOne(x => x.Organization).WithMany(x => x.Projects).HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EnvironmentEntity>(b =>
        {
            b.ToTable("Environments");
            b.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
            b.Property(x => x.Name).HasMaxLength(100).IsRequired();
            b.Property(x => x.Code).HasMaxLength(50).IsRequired();
            b.HasOne(x => x.Project).WithMany(x => x.Environments).HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<User>(b =>
        {
            b.ToTable("Users");
            b.HasIndex(x => x.Username).IsUnique();
            b.HasIndex(x => x.Email).IsUnique();
            b.Property(x => x.Username).HasMaxLength(80).IsRequired();
            b.Property(x => x.Email).HasMaxLength(200).IsRequired();
            b.Property(x => x.FullName).HasMaxLength(160).IsRequired();
            b.HasOne(x => x.Organization).WithMany(x => x.Users).HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Role>(b =>
        {
            b.ToTable("Roles");
            b.HasIndex(x => new { x.OrganizationId, x.Code }).IsUnique();
            b.Property(x => x.Name).HasMaxLength(100).IsRequired();
            b.Property(x => x.Code).HasMaxLength(100).IsRequired();
            b.HasOne(x => x.Organization).WithMany(x => x.Roles).HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Permission>(b =>
        {
            b.ToTable("Permissions");
            b.HasIndex(x => x.Code).IsUnique();
            b.Property(x => x.Code).HasMaxLength(120).IsRequired();
            b.Property(x => x.Module).HasMaxLength(80).IsRequired();
        });

        modelBuilder.Entity<UserRole>(b =>
        {
            b.ToTable("UserRoles");
            b.HasKey(x => new { x.UserId, x.RoleId });
            b.HasOne(x => x.User).WithMany(x => x.UserRoles).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.Role).WithMany(x => x.UserRoles).HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RolePermission>(b =>
        {
            b.ToTable("RolePermissions");
            b.HasKey(x => new { x.RoleId, x.PermissionId });
            b.HasOne(x => x.Role).WithMany(x => x.RolePermissions).HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.Permission).WithMany(x => x.RolePermissions).HasForeignKey(x => x.PermissionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ResourceScope>(b =>
        {
            b.ToTable("ResourceScopes");
            b.HasIndex(x => new { x.UserId, x.ScopeType, x.ScopeResourceId });
            b.HasIndex(x => new { x.RoleId, x.ScopeType, x.ScopeResourceId });
            b.HasOne(x => x.User).WithMany(x => x.ResourceScopes).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.Role).WithMany(x => x.ResourceScopes).HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserSession>(b =>
        {
            b.ToTable("UserSessions");
            b.HasIndex(x => x.RefreshTokenHash).IsUnique();
            b.HasIndex(x => new { x.UserId, x.ExpiresAtUtc });
            b.HasOne(x => x.User).WithMany(x => x.Sessions).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PasswordResetToken>(b =>
        {
            b.ToTable("PasswordResetTokens");
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Provider>(b =>
        {
            b.ToTable("Providers");
            b.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<Connection>(b =>
        {
            b.ToTable("Connections");
            b.HasIndex(x => new { x.OrganizationId, x.ProviderId });
            b.HasOne(x => x.Organization).WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.Provider).WithMany(x => x.Connections).HasForeignKey(x => x.ProviderId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Host>(b =>
        {
            b.ToTable("Hosts");
            b.HasIndex(x => new { x.OrganizationId, x.Hostname });
            b.HasIndex(x => x.Status);
            b.HasOne(x => x.Organization).WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.Project).WithMany(x => x.Hosts).HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne(x => x.Environment).WithMany(x => x.Hosts).HasForeignKey(x => x.EnvironmentId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne(x => x.Connection).WithMany(x => x.Hosts).HasForeignKey(x => x.ConnectionId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<VirtualMachine>(b =>
        {
            b.ToTable("VirtualMachines");
            b.HasIndex(x => new { x.HostId, x.ExternalId }).IsUnique();
            b.HasIndex(x => x.PowerState);
            b.HasOne(x => x.Host).WithMany(x => x.VirtualMachines).HasForeignKey(x => x.HostId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OperatingSystemInfo>(b =>
        {
            b.ToTable("OperatingSystems");
            b.HasIndex(x => x.HostId).IsUnique();
            b.HasOne(x => x.Host).WithOne(x => x.OperatingSystem).HasForeignKey<OperatingSystemInfo>(x => x.HostId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Disk>(b =>
        {
            b.ToTable("Disks");
            b.HasIndex(x => x.HostId);
            b.HasIndex(x => x.VirtualMachineId);
            b.HasOne(x => x.Host).WithMany(x => x.Disks).HasForeignKey(x => x.HostId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.VirtualMachine).WithMany(x => x.Disks).HasForeignKey(x => x.VirtualMachineId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<NetworkInterface>(b =>
        {
            b.ToTable("NetworkInterfaces");
            b.HasIndex(x => x.HostId);
            b.HasOne(x => x.Host).WithMany(x => x.NetworkInterfaces).HasForeignKey(x => x.HostId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Domain.Entities.Application>(b =>
        {
            b.ToTable("Applications");
            b.HasIndex(x => new { x.HostId, x.Name });
            b.HasOne(x => x.Host).WithMany(x => x.Applications).HasForeignKey(x => x.HostId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InstalledPackage>(b =>
        {
            b.ToTable("InstalledPackages");
            b.HasIndex(x => new { x.HostId, x.Name });
            b.HasOne(x => x.Host).WithMany(x => x.InstalledPackages).HasForeignKey(x => x.HostId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ServiceEntity>(b =>
        {
            b.ToTable("Services");
            b.HasIndex(x => new { x.HostId, x.ServiceName });
            b.HasOne(x => x.Host).WithMany(x => x.Services).HasForeignKey(x => x.HostId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<IISSite>(b =>
        {
            b.ToTable("IISSites");
            b.HasIndex(x => new { x.HostId, x.SiteName });
            b.HasOne(x => x.Host).WithMany(x => x.IISSites).HasForeignKey(x => x.HostId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<IISApplicationPool>(b =>
        {
            b.ToTable("IISApplicationPools");
            b.HasIndex(x => new { x.HostId, x.PoolName });
            b.HasOne(x => x.Host).WithMany(x => x.IISApplicationPools).HasForeignKey(x => x.HostId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DockerContainer>(b =>
        {
            b.ToTable("DockerContainers");
            b.HasIndex(x => new { x.HostId, x.ContainerId });
            b.HasOne(x => x.Host).WithMany(x => x.DockerContainers).HasForeignKey(x => x.HostId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InventorySnapshot>(b =>
        {
            b.ToTable("InventorySnapshots");
            b.HasIndex(x => new { x.HostId, x.CapturedAtUtc });
            b.HasOne(x => x.Host).WithMany(x => x.InventorySnapshots).HasForeignKey(x => x.HostId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AgentVersion>(b =>
        {
            b.ToTable("AgentVersions");
            b.HasIndex(x => new { x.Version, x.Platform, x.Architecture }).IsUnique();
        });

        modelBuilder.Entity<AgentToken>(b =>
        {
            b.ToTable("AgentTokens");
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasIndex(x => x.ExpiresAtUtc);
        });

        modelBuilder.Entity<AgentInstallation>(b =>
        {
            b.ToTable("AgentInstallations");
            b.HasIndex(x => x.HostId).IsUnique();
            b.HasIndex(x => x.AgentIdentifier).IsUnique();
            b.HasIndex(x => x.LastHeartbeatAtUtc);
            b.HasOne(x => x.Host).WithOne(x => x.AgentInstallation).HasForeignKey<AgentInstallation>(x => x.HostId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.AgentToken).WithMany().HasForeignKey(x => x.AgentTokenId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne(x => x.AgentVersion).WithMany().HasForeignKey(x => x.AgentVersionId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Alert>(b =>
        {
            b.ToTable("Alerts");
            b.HasIndex(x => new { x.HostId, x.Status });
            b.HasIndex(x => new { x.Severity, x.CreatedAtUtc });
            b.HasOne(x => x.Host).WithMany().HasForeignKey(x => x.HostId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Incident>(b =>
        {
            b.ToTable("Incidents");
            b.HasIndex(x => new { x.Status, x.Severity });
            b.HasOne(x => x.Alert).WithMany().HasForeignKey(x => x.AlertId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Operation>(b =>
        {
            b.ToTable("Operations");
            b.HasIndex(x => x.IdempotencyKey).IsUnique();
            b.HasIndex(x => new { x.Status, x.CreatedAtUtc });
        });

        modelBuilder.Entity<Approval>(b =>
        {
            b.ToTable("Approvals");
            b.HasIndex(x => new { x.OperationId, x.Status });
            b.HasOne(x => x.Operation).WithMany(x => x.Approvals).HasForeignKey(x => x.OperationId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditLog>(b =>
        {
            b.ToTable("AuditLogs");
            b.HasIndex(x => x.CreatedAtUtc);
            b.HasIndex(x => x.ActorUserId);
            b.HasIndex(x => new { x.EntityType, x.EntityId });
        });

        modelBuilder.Entity<NotificationChannel>(b =>
        {
            b.ToTable("NotificationChannels");
            b.HasIndex(x => x.OrganizationId);
        });

        modelBuilder.Entity<NotificationHistory>(b =>
        {
            b.ToTable("NotificationHistory");
            b.HasIndex(x => new { x.NotificationChannelId, x.SentAtUtc });
            b.HasOne(x => x.NotificationChannel).WithMany().HasForeignKey(x => x.NotificationChannelId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MonitoringRule>(b =>
        {
            b.ToTable("MonitoringRules");
            b.HasIndex(x => new { x.OrganizationId, x.MetricKey });
            b.Property(x => x.Name).HasMaxLength(150).IsRequired();
            b.Property(x => x.MetricKey).HasMaxLength(80).IsRequired();
        });

        // Global soft-delete filter for SoftDeletableEntity types
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(SoftDeletableEntity).IsAssignableFrom(entityType.ClrType))
            {
                var parameter = Expression.Parameter(entityType.ClrType, "e");
                var prop = Expression.Property(parameter, nameof(SoftDeletableEntity.IsDeleted));
                var condition = Expression.Equal(prop, Expression.Constant(false));
                var lambda = Expression.Lambda(condition, parameter);
                modelBuilder.Entity(entityType.ClrType).HasQueryFilter(lambda);
            }
        }
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAtUtc = now;
                entry.Entity.UpdatedAtUtc = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAtUtc = now;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
