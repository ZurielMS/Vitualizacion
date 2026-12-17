# Infrastructure Control Center — Arquitectura Definitiva y Especificación Técnica

> **Nombre del producto:** Infrastructure Control Center  
> **Nombre técnico:** `InfrastructureControlCenter`  
> **Lema:** *Control total de tu infraestructura, desde un solo lugar.*

---

## 1. Análisis de Requisitos y Entorno Verificado

Al iniciar la Fase 1 se verificaron las versiones disponibles en el entorno de desarrollo:

| Componente | Versión Seleccionada / Verificada | Justificación y Compatibilidad |
|---|---|---|
| **.NET / ASP.NET Core** | `.NET 9.0` (`SDK 9.0.321` verificado localmente) | Compilación y pruebas nativas inmediatas; estructura limpia preparada para migración directa a `net10.0` LTS al instalar el SDK 10. |
| **Entity Framework Core** | `9.0.x` + `Npgsql.EntityFrameworkCore.PostgreSQL 9.0.x` | Soporte nativo de `uuid`, `jsonb`, migraciones y consultas optimizadas en PostgreSQL. |
| **PostgreSQL** | `16-alpine` | Base relacional principal para inventario, configuración, RBAC, operaciones y auditoría. |
| **React + TypeScript** | `React 19` / `TypeScript 5.7+` + `Vite 6` | SPA 100% React con tipado estricto y compilación rápida. |
| **UI & Estado Frontend** | `Tailwind CSS 3.4`, `React Router 7`, `TanStack Query 5`, `Axios`, `React Hook Form`, `Zod`, `Lucide React`, `Recharts`, `@microsoft/signalr` | Stack completo solicitado en la Sección 3.1, responsive de `320 px` a `1920+ px`. |
| **Mensajería & Caché** | `RabbitMQ 3.13-management-alpine` + `Redis 7-alpine` | Colas asíncronas de operaciones y caché/coordinación. |
| **Monitoreo Open Source** | `Zabbix`, `Prometheus`, `Grafana OSS`, `Node/Windows Exporters`, `cAdvisor` | Series temporales y alertas 24/7 desacopladas de PostgreSQL. |
| **Reverse Proxy** | `Nginx Alpine` + TLS / Let's Encrypt | Terminación HTTPS, cabeceras de seguridad, rate limiting y proxy de API/SignalR/SPA. |

---

## 2. Arquitectura Definitiva

**Infrastructure Control Center (ICC)** implementa una arquitectura de **Monolito Modular Orientado a Eventos** respaldado por **Workers asíncronos**, **Conectores desacoplados (`IInfrastructureProvider`)** y **Agentes/Gateways con conexión saliente**.

1. **Frontend 100% React + TypeScript (SPA):** Sin vistas HTML generadas en servidor. Toda pantalla, tabla, formulario, modal, gráfica y menú se renderiza en React y consume exclusivamente las APIs REST (`/api/v1/...`) y WebSockets/SignalR (`/hubs/infrastructure`).
2. **Backend Modular ASP.NET Core:** Dividido en `Domain`, `Application`, `Infrastructure`, `Security`, `Modules`, `Connectors`, `Workers` y `API`. Toda petición pasa por validación JWT, políticas de autorización RBAC + alcance por recurso (`ResourceScopes`) y auditoría.
3. **Separación de Datos:** PostgreSQL almacena inventario estructural, relaciones, usuarios, roles, scopes, tokens, incidentes, operaciones y auditoría; Zabbix y Prometheus almacenan métricas temporales.
4. **Conectividad Segura (Outbound-First):** Ni SSH, ni WinRM, ni Docker Engine API se exponen a Internet. Los agentes Linux/Windows y el Hyper-V Windows Gateway abren conexiones HTTPS salientes hacia Nginx/API.
5. **Estrategia de Despliegue Local y Gratuito (Render + Alternativas):**
   - **Local:** `docker-compose.yml` completo + ejecución directa para vista previa visual antes de subir.
   - **Nube Gratuita:** `render.yaml` para Backend API + Frontend estático (o Cloudflare Pages / Vercel) + Neon/Supabase (PostgreSQL gratis) + Upstash (Redis) + CloudAMQP (RabbitMQ), y perfil completo de monitoreo para VPS gratuito (Oracle Cloud Always Free).

---

## 3. Diagrama de Componentes

```mermaid
flowchart TB
    subgraph Client["Frontend SPA (100% React + TypeScript)"]
        UI["AppLayout Responsive (320px - 1920px+)"]
        RQ["TanStack Query + Axios"]
        SR["SignalR Client"]
    end

    subgraph Edge["Borde y Seguridad"]
        Nginx["Nginx Reverse Proxy (HTTPS / TLS / Rate Limiting)"]
    end

    subgraph Backend["Backend ASP.NET Core (Modular)"]
        API["REST API v1 + Swagger + SignalR Hubs"]
        Sec["Security (Argon2id + JWT + TOTP 2FA + RBAC Scoped)"]
        App["Application & Modules"]
        Conn["Connectors (IInfrastructureProvider)"]
        Workers["Workers Asíncronos"]
    end

    subgraph Data["Persistencia y Mensajería"]
        PG["PostgreSQL 16 (33 Entidades UUID)"]
        RMQ["RabbitMQ"]
        Redis["Redis"]
    end

    subgraph Monitoring["Monitoreo 24/7"]
        Zbx["Zabbix Server"]
        Prom["Prometheus"]
        Graf["Grafana OSS"]
    end

    subgraph Infra["Infraestructura Administrada"]
        AgL["Agente Linux (infracontrol-agent)"]
        AgW["Agente Windows (InfrastructureControlAgent)"]
        HV["Hyper-V Windows Gateway"]
        Az["Microsoft Azure ARM"]
        Dk["Docker Engine + cAdvisor"]
    end

    UI --> RQ
    UI --> SR
    RQ -->|HTTPS| Nginx
    SR -->|WSS| Nginx
    Nginx --> API
    API --> Sec
    API --> App
    App --> Conn
    App --> PG
    App --> RMQ
    App --> Redis
    RMQ --> Workers
    Workers --> Conn
    Workers --> Zbx
    Workers --> Prom
    Conn --> Az
    Conn --> Dk
    AgL -->|HTTPS Saliente| Nginx
    AgW -->|HTTPS Saliente| Nginx
    HV -->|HTTPS Saliente| Nginx
    Prom --> AgL
    Prom --> AgW
    Prom --> Dk
    Zbx --> Graf
```

---

## 4. Modelo de Datos Relacional (PostgreSQL — 33 Entidades)

Todas las entidades utilizan `UUID` como clave primaria, timestamps en **UTC**, restricciones referenciales, índices optimizados y soporte de soft-delete (`IsDeleted`, `DeletedAtUtc`) en entidades administrativas/inventario.

```mermaid
erDiagram
    Organizations ||--o{ Projects : owns
    Projects ||--o{ Environments : defines
    Organizations ||--o{ Users : contains
    Users ||--o{ UserRoles : has
    Roles ||--o{ UserRoles : granted_to
    Roles ||--o{ RolePermissions : has
    Permissions ||--o{ RolePermissions : defines
    Users ||--o{ ResourceScopes : scoped_by
    Roles ||--o{ ResourceScopes : applies_with

    Providers ||--o{ Connections : uses
    Connections ||--o{ Hosts : discovers
    Projects ||--o{ Hosts : organizes
    Environments ||--o{ Hosts : classifies
    Hosts ||--o{ VirtualMachines : runs
    Hosts ||--o| OperatingSystems : runs
    Hosts ||--o{ Disks : contains
    Hosts ||--o{ NetworkInterfaces : attaches
    Hosts ||--o{ Applications : hosts
    Hosts ||--o{ InstalledPackages : tracks
    Hosts ||--o{ Services : runs
    Hosts ||--o{ IISSites : serves
    Hosts ||--o{ IISApplicationPools : manages
    Hosts ||--o{ DockerContainers : runs
    Hosts ||--o{ InventorySnapshots : snapshots

    Hosts ||--o| AgentInstallations : monitored_by
    AgentTokens ||--o| AgentInstallations : enrolls
    AgentVersions ||--o{ AgentInstallations : runs

    Hosts ||--o{ Alerts : emits
    Alerts ||--o{ Incidents : escalates_to
    Users ||--o{ Operations : requests
    Operations ||--o{ Approvals : requires
    Users ||--o{ AuditLogs : recorded_for
    NotificationChannels ||--o{ NotificationHistory : dispatches
```

### Catálogo de Entidades (Sección 23)

1. `Organizations` — Organizaciones raíz multi-tenant.
2. `Projects` — Proyectos asociados a una organización.
3. `Environments` — Entornos (`Producción`, `Staging`, `Desarrollo`, `QA`).
4. `Users` — Usuarios, credenciales con hash Argon2id, estado activo, secreto 2FA cifrado.
5. `Roles` — `Superadministrador`, `Administrador`, `Operador`, `Auditor`, `Desarrollador` y personalizados.
6. `Permissions` — Catálogo granular (`infrastructure.view` .. `settings.manage`).
7. `UserRoles` — Relación usuario-rol.
8. `RolePermissions` — Relación rol-permiso.
9. `ResourceScopes` — Permisos por alcance (`Organization`, `Project`, `Environment`, `Group`, `Host`, `VirtualMachine`, `Resource`, `Module`).
10. `Providers` — Catálogo de proveedores (`Azure`, `HyperV`, `VMware`, `Proxmox`, `KVM`, `Docker`, `Windows`, `Linux`, `Physical`).
11. `Connections` — Configuraciones y secretos cifrados de conectores.
12. `Hosts` — Servidores físicos, nodos e instancias registradas.
13. `VirtualMachines` — Máquinas virtuales de hipervisores y nube.
14. `OperatingSystems` — Distribución/edición, kernel/build, arquitectura.
15. `Disks` — Discos físicos/virtuales, particiones, puntos de montaje, capacidad.
16. `NetworkInterfaces` — NICs, IP, MAC, velocidad, VLAN.
17. `Applications` — Aplicaciones y roles/características detectadas.
18. `InstalledPackages` — Paquetes/programas instalados.
19. `Services` — Servicios systemd/Windows y tipo de inicio.
20. `IISSites` — Sitios IIS, bindings, SSL y expiración.
21. `IISApplicationPools` — Pools IIS, versión .NET y estado.
22. `DockerContainers` — Contenedores Docker, imagen, puertos y estado.
23. `AgentInstallations` — Registro de agentes activos, credencial individual y último heartbeat.
24. `AgentTokens` — Tokens temporales de un solo uso y revocables.
25. `AgentVersions` — Binarios versionados con SHA-256 y firma.
26. `Alerts` — Alertas generadas por umbrales o integraciones.
27. `Incidents` — Incidentes agrupados/críticos con seguimiento.
28. `Operations` — Operaciones remotas encoladas, idempotencia y resultado.
29. `Approvals` — Aprobaciones requeridas para acciones críticas.
30. `AuditLogs` — Bitácora inmutable en UTC con usuario, IP, acción, recurso y resultado.
31. `InventorySnapshots` — Instantáneas periódicas para comparación histórica.
32. `NotificationChannels` — Canales Email / Telegram cifrados.
33. `NotificationHistory` — Historial de envíos y errores de notificación.
*(Adicionalmente en Seguridad: `UserSessions` / `RefreshTokens` para control real de sesiones activas y revocación.)*

---

## 5. Contratos de Conectores (`IInfrastructureProvider`)

```csharp
public interface IInfrastructureProvider
{
    string ProviderCode { get; }
    ProviderCapabilities Capabilities { get; }
    Task<ConnectionTestResult> TestConnectionAsync(ProviderConnectionContext ctx, CancellationToken ct);
    Task<IReadOnlyList<HostInfo>> GetHostsAsync(ProviderConnectionContext ctx, CancellationToken ct);
    Task<IReadOnlyList<VirtualMachineInfo>> GetVirtualMachinesAsync(ProviderConnectionContext ctx, CancellationToken ct);
    Task<VirtualMachineInfo?> GetVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct);
    Task StartVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct);
    Task StopVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct);
    Task RestartVirtualMachineAsync(ProviderConnectionContext ctx, string id, CancellationToken ct);
}
```

Se complementa con interfaces segregadas por capacidad real (`IVirtualMachineLifecycleProvider`, `ISnapshotProvider`, `IStorageProvider`, `INetworkProvider`, `IContainerProvider`, `IIisProvider`, `IServiceControlProvider`, `IFileExplorerProvider`). Ningún conector simula operaciones no soportadas; consulta `Capabilities` antes de habilitar acciones.

---

## 6. Protocolo de Comunicación de Agentes

- **Transporte:** HTTPS obligatorio (TLS 1.2/1.3) con conexión iniciada siempre por el agente hacia el servidor central.
- **Fase 1 — Enrollment (`POST /api/v1/agents/enroll`):** Usa token de un solo uso, temporal y con alcance (`ProjectId`, `EnvironmentId`, `Group`). El servidor quema el token y emite `AgentId` + `AgentSecret` individual.
- **Fase 2 — Operación continua:**
  - `POST /api/v1/agents/heartbeat` (cada 30s): estado, versión, resumen CPU/RAM/Disco.
  - `POST /api/v1/agents/metrics` (cada 60s): métricas detalladas hacia pipeline/Zabbix/Prometheus.
  - `POST /api/v1/agents/inventory` (cada 15 min): OS, paquetes, servicios, procesos, puertos, IIS, Docker.
  - `POST /api/v1/agents/commands/poll` y `.../result`: comandos **tipados y permitidos** (sin shell arbitrario).
  - `GET /api/v1/agents/updates/manifest`: verificación obligatoria de `SHA-256` y firma criptográfica.

---

## 7. Estrategia de Seguridad

1. **Autenticación y Sesiones:** Hash de contraseñas con **Argon2id**, JWT de acceso corto (15 min) + Refresh Tokens rotatorios almacenados en BD (`UserSessions`) para cierre de sesión individual/global, soporte opcional de **2FA TOTP** y cambio/recuperación segura de contraseña.
2. **Autorización Backend (RBAC + ResourceScopes):** Ninguna ruta administrativa depende de ocultar botones en React. Cada endpoint evalúa el permiso (`users.manage`, `virtualmachines.restart`, etc.) y el alcance sobre el recurso destino.
3. **Cifrado y Secretos:** Clave maestra externa (`ICC_ENCRYPTION_KEY`) con **AES-256-GCM** para credenciales de conectores y secretos 2FA. Sin secretos hardcodeados en el repo.
4. **Protección de Borde:** HTTPS obligatorio en producción, CORS estricto por lista blanca, Rate Limiting en Nginx y ASP.NET Core, cabeceras de seguridad (`CSP`, `X-Frame-Options`, `X-Content-Type-Options`, `HSTS`).
5. **Auditoría Inmutable:** Registro automático en `AuditLogs` para login, fallos, cambios de usuarios/roles/permisos, sesiones y operaciones críticas.

---

## 8. Estructura del Proyecto

Implementada exactamente bajo `InfrastructureControlCenter/` conforme a la Sección 24 (`frontend/`, `backend/`, `agents/`, `monitoring/`, `infrastructure/`, `database/`, `scripts/`, `documentation/`, `tests/`, `docker-compose.yml`, `README.md`).

---

## 9. Plan por Fases y Criterios de Aceptación

| Fase | Alcance Principal | Criterios de Aceptación |
|---|---|---|
| **FASE 1 — Fundamentos** | Estructura, Docker Compose base, Nginx, PostgreSQL (33+ entidades + migraciones), Login/Sesiones/2FA, Usuarios, Roles, Permisos granulares + Scopes, Auditoría, Layout SPA React 100% responsive y Kit UI reutilizable | `dotnet build` y `dotnet test` pasan al 100%; `npm run build` y `npm test` pasan al 100%; responsive verificado `320px–1920px`; sin mocks en usuarios/roles/auditoría/auth; módulos de fases 2–8 marcados explícitamente como pendientes. |
| **FASE 2 — Monitoreo** | Zabbix, Prometheus, Grafana, Dashboard real, SignalR tiempo real, Alertas Email/Telegram | Métricas reales visibles y alertas funcionales. |
| **FASE 3 — Agentes** | Agente Linux, Agente Windows, `linux.sh`, `windows.ps1`, `.msi`, Enrollment, Heartbeat | Agente instalable, auto-registrado y reportando heartbeat/inventario. |
| **FASE 4 — Azure y Hyper-V** | Conector Azure ARM + Gateway Hyper-V saliente | Inventario y ciclo de vida de VMs reales sin exponer WinRM. |
| **FASE 5 — SO y Apps** | Inventario Windows/Linux, Explorador de archivos controlado, IIS, Docker | Acciones controladas reales y filtrado de secretos activo. |
| **FASE 6 — Otros Hipervisores** | VMware, Proxmox, KVM/QEMU | Descubrimiento y operaciones soportadas reales. |
| **FASE 7 — Centro de Operaciones** | RabbitMQ, Workers, Idempotencia, Aprobaciones duales, Auditoría avanzada | Flujo asíncrono completo con reintentos, timeouts y aprobaciones. |
| **FASE 8 — Producción** | Pruebas de carga/seguridad, Backup/Restore, Manuales completos, Despliegue | Plataforma lista para producción y despliegue en Render/VPS. |
