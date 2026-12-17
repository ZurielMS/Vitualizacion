using InfrastructureControlCenter.Application.Interfaces;
using InfrastructureControlCenter.Domain.Entities;
using InfrastructureControlCenter.Domain.Enums;
using InfrastructureControlCenter.Domain.Security;
using InfrastructureControlCenter.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InfrastructureControlCenter.Infrastructure.Persistence;

public sealed record SeedOptions(string AdminEmail, string AdminUsername, string AdminPassword);

public static class DatabaseSeeder
{
    public static async Task SeedAsync(
        AppDbContext db,
        IPasswordHasher passwordHasher,
        SeedOptions seedOptions,
        CancellationToken ct = default)
    {
        // 1. Sync Permissions catalog idempotently
        var existingPermissions = await db.Permissions.ToDictionaryAsync(p => p.Code, ct);
        foreach (var def in PermissionCatalog.All)
        {
            if (!existingPermissions.ContainsKey(def.Code))
            {
                var perm = new Permission
                {
                    Code = def.Code,
                    Module = def.Module,
                    Description = def.Description
                };
                db.Permissions.Add(perm);
                existingPermissions[def.Code] = perm;
            }
        }

        // 2. Seed supported Provider types idempotently
        var providerDefs = new (string Code, string Name, string Category, bool Supported)[]
        {
            ("azure", "Microsoft Azure", "Cloud", true),
            ("aws", "Amazon Web Services (EC2)", "Cloud", true),
            ("hyperv", "Microsoft Hyper-V", "Hypervisor", true),
            ("vmware", "VMware ESXi / vSphere", "Hypervisor", true),
            ("proxmox", "Proxmox VE", "Hypervisor", true),
            ("kvm", "KVM / QEMU", "Hypervisor", true),
            ("windows", "Windows Server", "OS", true),
            ("linux", "Linux Server", "OS", true),
            ("docker", "Docker Engine", "Container", true),
            ("physical", "Servidor Físico", "Hardware", true)
        };

        var existingProviders = await db.Providers.Select(p => p.Code).ToHashSetAsync(ct);
        foreach (var (code, name, category, supported) in providerDefs)
        {
            if (!existingProviders.Contains(code))
            {
                db.Providers.Add(new Provider
                {
                    Code = code,
                    Name = name,
                    Category = category,
                    IsSupported = supported
                });
            }
        }

        await db.SaveChangesAsync(ct);

        // 3. Seed default Organization, Project & Environments if none exist
        var org = await db.Organizations.FirstOrDefaultAsync(ct);
        if (org is null)
        {
            org = new Organization
            {
                Name = "Organización Principal",
                Slug = "principal",
                Description = "Organización raíz creada en la inicialización de Infrastructure Control Center",
                IsActive = true
            };
            db.Organizations.Add(org);

            var project = new Project
            {
                Organization = org,
                Name = "Infraestructura Central",
                Code = "CORE",
                Department = "Operaciones TI",
                Description = "Proyecto base para servidores y servicios centrales",
                IsActive = true
            };
            db.Projects.Add(project);

            db.Environments.AddRange(
                new EnvironmentEntity { Project = project, Name = "Producción", Code = "PROD", IsProduction = true },
                new EnvironmentEntity { Project = project, Name = "Staging", Code = "STG", IsProduction = false },
                new EnvironmentEntity { Project = project, Name = "Desarrollo", Code = "DEV", IsProduction = false }
            );

            await db.SaveChangesAsync(ct);
        }

        // 4. Seed System Roles idempotently
        var roleDefinitions = new Dictionary<string, (string Name, string Description, string[] Permissions)>
        {
            [SystemRoleCodes.SuperAdmin] = (
                "Superadministrador",
                "Control total sobre toda la plataforma, organizaciones, roles y seguridad",
                PermissionCatalog.All.Select(p => p.Code).ToArray()
            ),
            [SystemRoleCodes.Admin] = (
                "Administrador",
                "Administración operativa de infraestructura, virtualización, agentes y usuarios",
                PermissionCatalog.All.Select(p => p.Code).Where(c => c != PermissionCatalog.RolesManage).ToArray()
            ),
            [SystemRoleCodes.Operator] = (
                "Operador",
                "Monitoreo, control de ciclo de vida de VMs/servicios/IIS/Docker y reconocimiento de alertas",
                [
                    PermissionCatalog.InfrastructureView,
                    PermissionCatalog.VirtualMachinesView,
                    PermissionCatalog.VirtualMachinesStart,
                    PermissionCatalog.VirtualMachinesStop,
                    PermissionCatalog.VirtualMachinesRestart,
                    PermissionCatalog.VirtualMachinesSnapshot,
                    PermissionCatalog.StorageView,
                    PermissionCatalog.ServicesView,
                    PermissionCatalog.ServicesRestart,
                    PermissionCatalog.IisView,
                    PermissionCatalog.IisManage,
                    PermissionCatalog.DockerView,
                    PermissionCatalog.DockerManage,
                    PermissionCatalog.AgentsView,
                    PermissionCatalog.AlertsView,
                    PermissionCatalog.AlertsAcknowledge,
                    PermissionCatalog.ReportsView
                ]
            ),
            [SystemRoleCodes.Auditor] = (
                "Auditor",
                "Acceso de solo lectura a infraestructura, reportes y bitácora de auditoría",
                [
                    PermissionCatalog.InfrastructureView,
                    PermissionCatalog.VirtualMachinesView,
                    PermissionCatalog.StorageView,
                    PermissionCatalog.ServicesView,
                    PermissionCatalog.IisView,
                    PermissionCatalog.DockerView,
                    PermissionCatalog.AgentsView,
                    PermissionCatalog.AlertsView,
                    PermissionCatalog.ReportsView,
                    PermissionCatalog.ReportsExport,
                    PermissionCatalog.AuditView
                ]
            ),
            [SystemRoleCodes.Developer] = (
                "Desarrollador",
                "Consulta y operación controlada según alcances asignados (ej. Desarrollo/Staging)",
                [
                    PermissionCatalog.InfrastructureView,
                    PermissionCatalog.VirtualMachinesView,
                    PermissionCatalog.VirtualMachinesRestart,
                    PermissionCatalog.ServicesView,
                    PermissionCatalog.IisView,
                    PermissionCatalog.DockerView,
                    PermissionCatalog.DockerManage,
                    PermissionCatalog.AlertsView,
                    PermissionCatalog.ReportsView
                ]
            )
        };

        var existingRoles = await db.Roles
            .Include(r => r.RolePermissions)
            .Where(r => r.OrganizationId == org.Id)
            .ToDictionaryAsync(r => r.Code, ct);

        Role? superAdminRole = null;

        foreach (var (code, def) in roleDefinitions)
        {
            if (!existingRoles.TryGetValue(code, out var role))
            {
                role = new Role
                {
                    OrganizationId = org.Id,
                    Name = def.Name,
                    Code = code,
                    Description = def.Description,
                    IsSystemRole = true
                };
                db.Roles.Add(role);
                existingRoles[code] = role;
            }

            if (code == SystemRoleCodes.SuperAdmin)
                superAdminRole = role;

            var currentPermIds = role.RolePermissions.Select(rp => rp.PermissionId).ToHashSet();
            foreach (var permCode in def.Permissions)
            {
                if (existingPermissions.TryGetValue(permCode, out var perm) && !currentPermIds.Contains(perm.Id))
                {
                    db.RolePermissions.Add(new RolePermission { Role = role, Permission = perm });
                }
            }
        }

        await db.SaveChangesAsync(ct);

        // 5. Seed initial SuperAdmin user ONLY if no users exist yet
        if (!await db.Users.AnyAsync(ct))
        {
            var adminUser = new User
            {
                OrganizationId = org.Id,
                Username = seedOptions.AdminUsername,
                Email = seedOptions.AdminEmail.ToLowerInvariant(),
                FullName = "Super Administrador ICC",
                Department = "Seguridad e Infraestructura",
                PasswordHash = passwordHasher.Hash(seedOptions.AdminPassword),
                IsActive = true,
                TwoFactorEnabled = false
            };

            db.Users.Add(adminUser);

            if (superAdminRole is not null)
            {
                db.UserRoles.Add(new UserRole
                {
                    User = adminUser,
                    Role = superAdminRole
                });
            }

            db.ResourceScopes.Add(new ResourceScope
            {
                User = adminUser,
                ScopeType = ResourceScopeType.Global,
                Effect = ScopeAccessEffect.Allow
            });

            db.AuditLogs.Add(new AuditLog
            {
                OrganizationId = org.Id,
                ActorUserId = adminUser.Id,
                ActorUsername = adminUser.Username,
                Action = "system.seed.initialized",
                EntityType = nameof(User),
                EntityId = adminUser.Id.ToString(),
                Succeeded = true,
                DetailsJson = "{\"note\":\"Inicialización automática de roles, permisos y superadministrador\"}"
            });

            await db.SaveChangesAsync(ct);
        }

        // 6. Seed default Monitoring Rules (Section 17) idempotently
        if (!await db.MonitoringRules.AnyAsync(r => r.OrganizationId == org.Id, ct))
        {
            db.MonitoringRules.AddRange(
                new MonitoringRule { OrganizationId = org.Id, Name = "CPU crítica > 85%", MetricKey = "cpu_usage", Operator = ">", ThresholdValue = 85, Severity = AlertSeverity.High, IsEnabled = true },
                new MonitoringRule { OrganizationId = org.Id, Name = "RAM crítica > 90%", MetricKey = "ram_usage", Operator = ">", ThresholdValue = 90, Severity = AlertSeverity.Critical, IsEnabled = true },
                new MonitoringRule { OrganizationId = org.Id, Name = "Disco lleno > 85%", MetricKey = "disk_usage", Operator = ">", ThresholdValue = 85, Severity = AlertSeverity.High, IsEnabled = true },
                new MonitoringRule { OrganizationId = org.Id, Name = "Servidor sin comunicación > 3 min", MetricKey = "heartbeat_offline_minutes", Operator = ">", ThresholdValue = 3, Severity = AlertSeverity.Critical, IsEnabled = true },
                new MonitoringRule { OrganizationId = org.Id, Name = "Servicio crítico detenido", MetricKey = "service_down", Operator = "==", ThresholdValue = 1, Severity = AlertSeverity.Critical, IsEnabled = true },
                new MonitoringRule { OrganizationId = org.Id, Name = "Certificado SSL próximo a vencer (< 15 días)", MetricKey = "ssl_expiry_days", Operator = "<", ThresholdValue = 15, Severity = AlertSeverity.Medium, IsEnabled = true },
                new MonitoringRule { OrganizationId = org.Id, Name = "Contenedor Docker detenido inesperadamente", MetricKey = "docker_stopped", Operator = "==", ThresholdValue = 1, Severity = AlertSeverity.High, IsEnabled = true },
                new MonitoringRule { OrganizationId = org.Id, Name = "Sitio IIS no disponible", MetricKey = "iis_down", Operator = "==", ThresholdValue = 1, Severity = AlertSeverity.High, IsEnabled = true }
            );
            await db.SaveChangesAsync(ct);
        }
    }
}
