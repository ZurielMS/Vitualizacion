# Manual de Administración — Operación 24/7

## 1. Panel General y Auto-refresco

- Desde el encabezado de todas las vistas dispones de:
  - **Botón `Actualizar`:** fuerza recarga inmediata contra el backend (`refetchQueries` activo) y muestra hora exacta de actualización.
  - **Selector `Auto`:** configura auto-refresco cada `10 seg`, `30 seg`, `1 min`, `5 min` o `Pausado`.
  - **Indicador `En vivo` (SignalR):** recibe alertas, cambios de agentes y resultados de operaciones sin recargar la página.

## 2. Monitoreo 24/7, Reglas y Notificaciones

En **Operaciones → Monitoreo**:
- **Motores:** configura endpoints y credenciales (cifradas AES-256-GCM) de Zabbix, Prometheus y Grafana.
- **Umbrales y reglas:** administra reglas de CPU (`>85%`), RAM (`>90%`), Disco (`>85%`), desconexión (`>3 min`) y expiración SSL.
- **Notificaciones:** registra canales de **Correo SMTP** o **Telegram Bot** y consulta la bitácora de envíos y fallos.

## 3. Virtualizaciones e Hipervisores

En **General → Virtualizaciones** puedes registrar y sincronizar:
- **Microsoft Azure:** Tenant ID, Client ID, Secret y Subscription ID (ARM API).
- **AWS EC2:** Access Key ID, Secret Access Key y Región (autenticación SigV4 nativa).
- **VMware vSphere / Proxmox VE:** endpoint REST API y token/credenciales cifradas.
- **Microsoft Hyper-V / KVM-QEMU:** genera credenciales de Gateway saliente (sin exponer WinRM ni SSH a Internet).

## 4. Infrastructure Command Center (Operaciones Remotas)

En **Operaciones → Operaciones**:
- Todas las acciones remotas pasan por lista blanca tipada (`system.healthcheck`, `monitoring.evaluate`, control de servicios, IIS, Docker, VMs), cola RabbitMQ, control de timeout, prevención de duplicados por idempotencia y **aprobación dual** para operaciones críticas.

## 5. Respaldo (Backup) y Restauración (Restore)

### Generar respaldo PostgreSQL verificado

Windows PowerShell:
```powershell
.\scripts\backup-postgres.ps1
```
Linux / Bash:
```bash
bash ./scripts/backup-postgres.sh
```
Genera un archivo `.sql.gz` y su huella `.sha256` en `database/backups/` manteniendo los últimos 14 respaldos.

### Restaurar un respaldo

Windows PowerShell:
```powershell
.\scripts\restore-postgres.ps1 -BackupFile .\database\backups\infracontrol-YYYYMMDD-HHMMSS.sql.gz
```
Linux / Bash:
```bash
bash ./scripts/restore-postgres.sh ./database/backups/infracontrol-YYYYMMDD-HHMMSS.sql.gz
```

## 6. Pruebas de carga y salud de plataforma

- Salud JSON: `GET /health`
- Métricas Prometheus de autovigilancia: `GET /metrics`
- Estado de fases y conteos: `GET /api/v1/system/modules-status`
- Prueba de carga concurrente incluida:
  ```powershell
  .\scripts\load-test.ps1 -BaseUrl http://localhost -Requests 60 -Concurrency 10
  ```
