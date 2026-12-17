namespace InfrastructureControlCenter.Domain.Security;

public sealed record PermissionDefinition(string Code, string Module, string Description);

public static class PermissionCatalog
{
    public const string InfrastructureView = "infrastructure.view";
    public const string InfrastructureCreate = "infrastructure.create";
    public const string InfrastructureUpdate = "infrastructure.update";
    public const string InfrastructureDelete = "infrastructure.delete";

    public const string VirtualMachinesView = "virtualmachines.view";
    public const string VirtualMachinesStart = "virtualmachines.start";
    public const string VirtualMachinesStop = "virtualmachines.stop";
    public const string VirtualMachinesRestart = "virtualmachines.restart";
    public const string VirtualMachinesCreate = "virtualmachines.create";
    public const string VirtualMachinesDelete = "virtualmachines.delete";
    public const string VirtualMachinesResize = "virtualmachines.resize";
    public const string VirtualMachinesSnapshot = "virtualmachines.snapshot";

    public const string StorageView = "storage.view";
    public const string StorageManage = "storage.manage";

    public const string ServicesView = "services.view";
    public const string ServicesRestart = "services.restart";

    public const string IisView = "iis.view";
    public const string IisManage = "iis.manage";

    public const string DockerView = "docker.view";
    public const string DockerManage = "docker.manage";

    public const string AgentsView = "agents.view";
    public const string AgentsInstall = "agents.install";
    public const string AgentsUpdate = "agents.update";
    public const string AgentsRevoke = "agents.revoke";

    public const string AlertsView = "alerts.view";
    public const string AlertsAcknowledge = "alerts.acknowledge";

    public const string ReportsView = "reports.view";
    public const string ReportsExport = "reports.export";

    public const string UsersManage = "users.manage";
    public const string RolesManage = "roles.manage";

    public const string AuditView = "audit.view";
    public const string SettingsManage = "settings.manage";

    public static readonly IReadOnlyList<PermissionDefinition> All =
    [
        new(InfrastructureView, "Infraestructura", "Consultar organizaciones, proyectos, hosts y recursos"),
        new(InfrastructureCreate, "Infraestructura", "Registrar nuevos hosts, proyectos o conexiones"),
        new(InfrastructureUpdate, "Infraestructura", "Actualizar configuración de recursos de infraestructura"),
        new(InfrastructureDelete, "Infraestructura", "Eliminar registros de infraestructura"),

        new(VirtualMachinesView, "Virtualización", "Consultar máquinas virtuales e hipervisores"),
        new(VirtualMachinesStart, "Virtualización", "Encender máquinas virtuales"),
        new(VirtualMachinesStop, "Virtualización", "Apagar máquinas virtuales"),
        new(VirtualMachinesRestart, "Virtualización", "Reiniciar máquinas virtuales"),
        new(VirtualMachinesCreate, "Virtualización", "Crear nuevas máquinas virtuales"),
        new(VirtualMachinesDelete, "Virtualización", "Eliminar máquinas virtuales"),
        new(VirtualMachinesResize, "Virtualización", "Modificar CPU y RAM de máquinas virtuales"),
        new(VirtualMachinesSnapshot, "Virtualización", "Crear, restaurar y eliminar snapshots/checkpoints"),

        new(StorageView, "Almacenamiento", "Consultar discos, particiones y volúmenes"),
        new(StorageManage, "Almacenamiento", "Administrar discos y almacenamiento"),

        new(ServicesView, "Servicios", "Consultar servicios y procesos"),
        new(ServicesRestart, "Servicios", "Reiniciar servicios autorizados"),

        new(IisView, "IIS", "Consultar sitios, pools y certificados IIS"),
        new(IisManage, "IIS", "Iniciar, detener y reciclar sitios y Application Pools IIS"),

        new(DockerView, "Docker", "Consultar contenedores, imágenes, redes y volúmenes"),
        new(DockerManage, "Docker", "Iniciar, detener y reiniciar contenedores Docker"),

        new(AgentsView, "Agentes", "Consultar agentes instalados y su estado"),
        new(AgentsInstall, "Agentes", "Generar tokens e instaladores personalizados"),
        new(AgentsUpdate, "Agentes", "Actualizar versiones de agentes"),
        new(AgentsRevoke, "Agentes", "Revocar o desinstalar agentes"),

        new(AlertsView, "Alertas", "Consultar alertas e incidentes"),
        new(AlertsAcknowledge, "Alertas", "Reconocer, comentar y resolver alertas"),

        new(ReportsView, "Reportes", "Consultar reportes de plataforma"),
        new(ReportsExport, "Reportes", "Exportar reportes en PDF, Excel y CSV"),

        new(UsersManage, "Seguridad", "Crear, editar, bloquear usuarios y asignar alcances"),
        new(RolesManage, "Seguridad", "Crear y administrar roles y matrices de permisos"),

        new(AuditView, "Auditoría", "Consultar registros de auditoría inmutables"),
        new(SettingsManage, "Configuración", "Administrar parámetros globales de la plataforma")
    ];
}

public static class SystemRoleCodes
{
    public const string SuperAdmin = "superadministrador";
    public const string Admin = "administrador";
    public const string Operator = "operador";
    public const string Auditor = "auditor";
    public const string Developer = "desarrollador";
}
