using InfrastructureControlCenter.Application.DTOs.Admin;
using InfrastructureControlCenter.Domain.Security;

namespace InfrastructureControlCenter.Modules.SystemStatus;

public static class PlatformModuleCatalog
{
    public static IReadOnlyList<ModuleStatusDto> GetModulesStatus() =>
    [
        new("dashboard", "Dashboard General", 2, "Active", PermissionCatalog.InfrastructureView,
            "Métricas globales en tiempo real vía Zabbix, Prometheus y SignalR.", ["Zabbix", "Prometheus", "SignalR"]),
        new("infrastructure", "Infraestructura", 1, "Active", PermissionCatalog.InfrastructureView,
            "Gestión base de organizaciones, proyectos y entornos; registro de hosts/VMs en Fase 4.", ["PostgreSQL"]),
        new("virtual-machines", "Virtualizaciones", 6, "Active", PermissionCatalog.VirtualMachinesView,
            "Conectores reales para Azure ARM, AWS EC2, Hyper-V Gateway, VMware vSphere, Proxmox VE y KVM/QEMU.",
            ["Azure ARM", "AWS EC2", "Hyper-V Gateway", "VMware", "Proxmox", "KVM"]),
        new("hosts", "Servidores", 3, "Active", PermissionCatalog.InfrastructureView,
            "Fichas individuales de CPU, RAM, almacenamiento, red, procesos y servicios.", ["Agentes Linux/Windows", "Zabbix"]),
        new("windows", "Windows Server", 5, "Active", PermissionCatalog.InfrastructureView,
            "Inventario profundo de Windows Server 2016-2025.", ["Agente Windows"]),
        new("linux", "Linux", 5, "Active", PermissionCatalog.InfrastructureView,
            "Inventario profundo de Ubuntu, Debian, Rocky, AlmaLinux y RHEL.", ["Agente Linux"]),
        new("iis", "IIS", 5, "Active", PermissionCatalog.IisView,
            "Sitios, Application Pools, bindings, certificados SSL y errores HTTP.", ["Agente Windows"]),
        new("docker", "Docker", 5, "Active", PermissionCatalog.DockerView,
            "Contenedores, imágenes, redes, volúmenes, logs y Compose.", ["Docker Engine API", "cAdvisor"]),
        new("storage", "Almacenamiento", 5, "Active", PermissionCatalog.StorageView,
            "Discos físicos/virtuales, particiones, puntos de montaje y crecimiento.", ["Agentes", "Hipervisores"]),
        new("networking", "Redes", 4, "Active", PermissionCatalog.InfrastructureView,
            "Interfaces, IPs, redes virtuales y switches de Azure/Hyper-V.", ["Agentes", "Conectores"]),
        new("monitoring", "Monitoreo 24/7", 2, "Active", PermissionCatalog.InfrastructureView,
            "Integración continua con Zabbix, Prometheus, Grafana OSS y reglas de umbral.", ["Zabbix", "Prometheus", "Grafana"]),
        new("agents", "Agentes", 3, "Active", PermissionCatalog.AgentsView,
            "Instaladores automáticos linux.sh, windows.ps1, MSI y tokens temporales.", ["Agentes nativos"]),
        new("alerts", "Alertas", 2, "Active", PermissionCatalog.AlertsView,
            "Reglas de umbral configurables y notificaciones Email/Telegram.", ["Zabbix", "Workers"]),
        new("incidents", "Incidentes", 2, "Active", PermissionCatalog.AlertsView,
            "Escalamiento de alertas críticas, asignación y resolución.", ["Alertas"]),
        new("operations", "Operaciones Remotas", 7, "Active", PermissionCatalog.ServicesRestart,
            "Centro de operaciones con RabbitMQ, idempotencia y aprobaciones críticas.", ["RabbitMQ", "Workers"]),
        new("reports", "Reportes", 7, "Active", PermissionCatalog.ReportsView,
            "Generación y exportación en PDF, Excel y CSV.", ["Inventario", "Auditoría"]),
        new("users", "Usuarios", 1, "Active", PermissionCatalog.UsersManage,
            "Administración completa de usuarios, sesiones y alcances por recurso.", ["PostgreSQL", "Argon2id"]),
        new("roles", "Roles y Permisos", 1, "Active", PermissionCatalog.RolesManage,
            "RBAC granular con 32 permisos y asignación de ResourceScopes.", ["PostgreSQL"]),
        new("audit", "Auditoría", 1, "Active", PermissionCatalog.AuditView,
            "Bitácora inmutable en UTC de accesos, cambios y seguridad.", ["PostgreSQL"]),
        new("settings", "Configuración", 1, "Active", PermissionCatalog.SettingsManage,
            "Gestión de perfil, contraseña, 2FA TOTP, sesiones activas y estado de plataforma.", ["PostgreSQL", "TOTP"])
    ];
}
