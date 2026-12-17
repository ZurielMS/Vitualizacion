# Manual de Roles, Permisos y Auditoría

## 1. Roles base del sistema

1. **Superadministrador:** acceso total a los 32 permisos, administración multi-organización, roles y configuración global.
2. **Administrador:** gestión operativa de infraestructura, virtualizaciones, agentes, alertas, usuarios y reportes.
3. **Operador:** monitoreo 24/7, control del ciclo de vida de VMs, reinicio de servicios, IIS/Docker y reconocimiento de alertas.
4. **Auditor:** acceso de solo lectura transversal a infraestructura, reportes, alertas y bitácora inmutable de auditoría.
5. **Desarrollador:** consulta y operación controlada limitada por alcances asignados (`ResourceScopes`, p. ej. solo entornos de Desarrollo/Staging).
6. **Personalizado:** roles creados a medida desde **Administración → Roles y permisos**.

## 2. Catálogo de permisos granulares (32 permisos)

- **Infraestructura:** `infrastructure.view`, `infrastructure.create`, `infrastructure.update`, `infrastructure.delete`
- **Máquinas virtuales:** `virtualmachines.view`, `virtualmachines.start`, `virtualmachines.stop`, `virtualmachines.restart`, `virtualmachines.create`, `virtualmachines.delete`, `virtualmachines.resize`, `virtualmachines.snapshot`
- **Almacenamiento y servicios:** `storage.view`, `storage.manage`, `services.view`, `services.restart`
- **IIS y Docker:** `iis.view`, `iis.manage`, `docker.view`, `docker.manage`
- **Agentes:** `agents.view`, `agents.install`, `agents.update`, `agents.revoke`
- **Alertas y reportes:** `alerts.view`, `alerts.acknowledge`, `reports.view`, `reports.export`
- **Administración:** `users.manage`, `roles.manage`, `audit.view`, `settings.manage`

Toda autorización se valida estrictamente en el backend mediante `PermissionAuthorizationHandler` (`[HasPermission]`).

## 3. Alcances por recurso (`ResourceScopes`)

Desde **Administración → Usuarios → Alcances** se pueden asignar reglas **Allow** o **Deny** por:
- `Organization`, `Project`, `Environment`, `Group`, `Host`, `Server`, `VirtualMachine`, `Resource` y `Module`.

## 4. Auditoría inmutable

- Todas las operaciones críticas (login, fallos de acceso, creación/edición/baja de usuarios, permisos, tokens/revocación de agentes, acciones sobre VMs, deshabilitación/eliminación de hosts y operaciones remotas) quedan registradas en `AuditLogs` con fecha UTC, actor, IP de origen (`X-Forwarded-For` soportado), recurso y resultado.
- La vista **Administración → Auditoría** es estrictamente de solo lectura y no expone acciones de modificación ni borrado.
