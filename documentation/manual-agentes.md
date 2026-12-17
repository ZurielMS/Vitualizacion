# Manual de Agentes — Instalación, Red y Baja Segura

## 1. Arquitectura de agentes

Los agentes (`infracontrol-agent` en Linux y `InfrastructureControlAgent` en Windows) se comunican **únicamente de forma saliente** por HTTP/HTTPS hacia el backend central:

- **Enrollment:** token temporal de un solo uso (`POST /api/v1/agents/enroll`) que entrega credenciales individuales renovables (`X-Agent-Id` + `X-Agent-Secret`).
- **Heartbeat:** cada `30 s` con métricas rápidas de CPU, RAM, disco y uptime.
- **Inventario profundo:** cada `15 min` (SO, discos, interfaces, servicios, paquetes, Docker/IIS).

## 2. Qué IP o URL ingresar según tu escenario

En **Operaciones → Agentes → Instalar nuevo agente → IP o URL del servidor InfraControl** siempre debes indicar la dirección donde responde **el servidor InfraControl** (nunca la IP de la VM que vas a monitorear):

| Escenario de la VM | Qué colocar en IP / URL | Requisito de red |
|---|---|---|
| Misma PC / WSL local | `localhost` o `http://localhost` | Puerto `80` local activo |
| VM en LAN / Hyper-V local | `192.168.x.x` o `172.18.16.1` | Regla entrante TCP `80` permitida en Firewall de Windows |
| VPN privada (NetBird / Tailscale / WireGuard) | IP VPN del host (ej. `100.65.x.x`) | Ambos equipos conectados a la misma red VPN |
| Nube (Azure, AWS, GCP, Proxmox remoto, Render) | IP pública o dominio HTTPS (ej. `https://infracontrol.tudominio.com`) | Puerto `80`/`443` accesible desde Internet |

> Tanto la interfaz web como `linux.sh`, `windows.ps1` y los binarios aceptan **pura IP** sin `http://` (anteponen `http://` automáticamente).

## 3. Instalación rápida en Linux

Descarga el script preconfigurado desde el portal (`install-infracontrol-<grupo>.sh`), cópialo a tu carpeta Home (`~`) y ejecuta:

```bash
sudo bash ~/install-infracontrol-produccion.sh
```

Comandos útiles en el servidor Linux:
```bash
sudo systemctl status infracontrol-agent
sudo systemctl restart infracontrol-agent
sudo journalctl -u infracontrol-agent -f
infracontrol-agent --version
```

## 4. Instalación rápida en Windows Server (2016–2025)

Ejecuta PowerShell **como Administrador**:

```powershell
Invoke-WebRequest -Uri "https://monitor.tudominio.com/install/windows.ps1" -OutFile "windows.ps1"
powershell.exe -ExecutionPolicy Bypass -File .\windows.ps1 -Server "monitor.tudominio.com" -Token "TOKEN_GENERADO" -Name $env:COMPUTERNAME
```

Administración del servicio:
```powershell
Get-Service InfrastructureControlAgent
Restart-Service InfrastructureControlAgent
```

## 5. Cómo deshabilitar o quitar servidores

1. **Deshabilitar temporalmente (Mantenimiento):** en **Servidores** o dentro de la ficha del servidor haz clic en **Deshabilitar**. Se pausan las alertas automáticas sin perder historial ni inventario. Puedes reactivarlo en cualquier momento con **Habilitar**.
2. **Quitar del inventario:** haz clic en **Quitar servidor** (papelera). Esto revoca el agente en backend e impide nuevos reportes.
3. **Desinstalar el agente local en el servidor:**
   - **Linux:**
     ```bash
     sudo systemctl stop infracontrol-agent 2>/dev/null || true
     sudo systemctl disable infracontrol-agent 2>/dev/null || true
     sudo rm -f /etc/systemd/system/infracontrol-agent.service /usr/local/bin/infracontrol-agent
     sudo rm -rf /etc/infracontrol /var/log/infracontrol
     ```
   - **Windows (PowerShell Administrador):**
     ```powershell
     Stop-Service InfrastructureControlAgent -Force -ErrorAction SilentlyContinue
     sc.exe delete InfrastructureControlAgent
     Remove-Item -Recurse -Force "$env:ProgramFiles\InfrastructureControlAgent", "C:\ProgramData\InfrastructureControlAgent" -ErrorAction SilentlyContinue
     ```
