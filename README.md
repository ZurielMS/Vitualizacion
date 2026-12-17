# Infrastructure Control Center (InfraControl)

> **Control total de tu infraestructura, desde un solo lugar.**

Plataforma empresarial autohospedada para monitoreo 24/7, inventario, administración y gestión centralizada de infraestructura heterogénea: **Microsoft Azure, AWS EC2, Microsoft Hyper-V, VMware vSphere/ESXi, Proxmox VE, KVM/QEMU, Windows Server, Linux, IIS y Docker**.

## Estado del Proyecto (Fases 1–8 Completadas)

- **Fase 1 — Fundamentos y Seguridad:** ASP.NET Core (.NET 9), PostgreSQL (34 entidades con UUID, soft-delete y auditoría), React + TypeScript + Tailwind CSS responsive (`320 px` a `1920+ px`), Argon2id, JWT + Refresh Tokens rotatorios, 2FA TOTP, 32 permisos granulares RBAC + `ResourceScopes`.
- **Fase 2 — Monitoreo 24/7 y Observabilidad:** Integración real con Zabbix, Prometheus, Grafana OSS, reglas de umbral configurables, notificaciones Email/Telegram, franja NOC estilo 24x7, auto-refresco configurable y actualizaciones en tiempo real por SignalR.
- **Fase 3 — Agentes e Instaladores Automáticos:** Agentes nativos Linux/Windows (`linux.sh`, `windows.ps1`), registro mediante tokens temporales de un solo uso, verificación SHA-256, heartbeat, métricas en vivo y baja/deshabilitación segura.
- **Fase 4 y 6 — Virtualizaciones:** Conectores reales `IInfrastructureProvider` para **Microsoft Azure (ARM + Entra ID)**, **AWS EC2 (SigV4)**, **Hyper-V Gateway**, **VMware vSphere/ESXi**, **Proxmox VE** y **KVM/QEMU**.
- **Fase 5 — Sistemas y Cargas:** Inventario profundo Windows/Linux, explorador controlado de archivos (bloqueando rutas con secretos), administrador IIS y Docker Engine.
- **Fase 7 — Centro de Operaciones y Reportes:** Cola asíncrona RabbitMQ, Workers con reintentos/timeouts/idempotencia, aprobaciones duales y exportación real PDF / Excel (.xlsx) / CSV.
- **Fase 8 — Producción y Autovigilancia:** Endpoint `/metrics` para Prometheus, scripts de backup/restore con SHA-256, pruebas automatizadas de seguridad y carga, configuración TLS Let's Encrypt y manifiesto `render.yaml` listo para nube.

## Documentación y Manuales

- [Arquitectura Definitiva y Modelo de Datos](./documentation/arquitectura.md)
- [Manual de Instalación (Docker Compose, Nginx y HTTPS)](./documentation/manual-instalacion.md)
- [Manual de Administración (Operación 24/7, Backups y Command Center)](./documentation/manual-administracion.md)
- [Manual de Agentes (Linux, Windows, Redes/VPN/Nube y Baja)](./documentation/manual-agentes.md)
- [Manual de Roles, Permisos y Auditoría](./documentation/manual-roles-permisos.md)
- [Guía de Despliegue Gratis (Render, Neon, Cloudflare Pages y Túneles)](./documentation/manual-despliegue-gratis.md)

## Inicio Rápido (Docker Compose)

```powershell
cd InfrastructureControlCenter
Copy-Item .env.example .env
# Edita .env con claves seguras (ICC_JWT_SECRET, ICC_ENCRYPTION_KEY, POSTGRES_PASSWORD)
docker compose up -d --build
```

Accede a `http://localhost` (o a la IP/dominio de tu servidor). Credenciales iniciales configurables por variables `Seed__*`: `superadmin` / `Admin#ChangeMe2026!`.
