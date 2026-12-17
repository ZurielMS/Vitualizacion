# Manual de Instalación — Infrastructure Control Center

## 1. Requisitos previos

- **Docker Engine** 24+ y **Docker Compose** v2+.
- Puertos disponibles en el servidor anfitrión: `80` (HTTP), `443` (HTTPS).
- Opcional para desarrollo local sin contenedores: **.NET SDK 9.0+** y **Node.js 20/22+**.

## 2. Configuración inicial de variables de entorno

```bash
cd InfrastructureControlCenter
cp .env.example .env
```

Variables obligatorias a cambiar antes de exponer en producción:

- `POSTGRES_PASSWORD`: contraseña segura para PostgreSQL.
- `ICC_JWT_SECRET`: cadena aleatoria mínima de 32 caracteres.
- `ICC_ENCRYPTION_KEY`: clave AES-256-GCM en Base64 de 32 bytes (puedes generarla con `openssl rand -base64 32`).
- `ICC_SEED_ADMIN_PASSWORD`: contraseña inicial del usuario `superadmin` (cámbiala también tras el primer ingreso en **Configuración**).
- `ICC_ALLOWED_ORIGINS`: orígenes permitidos separados por coma (ej. `https://monitor.tudominio.com`).

## 3. Despliegue base con Docker Compose

```bash
docker compose up -d --build
```

Servicios levantados:
- `icc-postgres` (PostgreSQL 16)
- `icc-rabbitmq` (RabbitMQ 3 Management)
- `icc-redis` (Redis 7)
- `icc-backend` (API REST ASP.NET Core + SignalR + Workers)
- `icc-frontend` (SPA React + TypeScript servida por Nginx)
- `icc-nginx` (Reverse Proxy con rate-limiting y WebSockets)

### Activar motores Zabbix + Prometheus + Grafana OSS

```bash
docker compose --profile monitoring up -d --build
```

Puertos adicionales:
- Prometheus: `9090` (incluye scrape automático de autovigilancia hacia `backend:8080/metrics`)
- Grafana OSS: `3001`
- Zabbix Web: `8081`

## 4. HTTPS obligatorio con Nginx + Let's Encrypt

Para producción con dominio propio, utiliza [infrastructure/nginx/nginx-https.conf.example](../infrastructure/nginx/nginx-https.conf.example):

1. Emite certificados TLS con Certbot en tu host Linux:
   ```bash
   sudo certbot certonly --webroot -w /var/www/certbot -d monitor.tudominio.com
   ```
2. Monta `/etc/letsencrypt` en `icc-nginx` dentro de `docker-compose.yml` y reemplaza `default.conf` con la plantilla HTTPS (TLS 1.2/1.3, HSTS y redirección `301`).
3. Verifica con:
   ```bash
   docker compose exec nginx nginx -t
   curl -I https://monitor.tudominio.com/health
   ```

## 5. Compilación de binarios de agentes

Antes de instalar agentes desde el portal, asegúrate de tener los binarios generados en `agents/dist/`:

```powershell
.\scripts\build-agents.ps1
```

Esto compila los ejecutables autocontenidos para **Linux x64**, **Linux ARM64** y **Windows x64**. Para generar el `.msi` instala WiX Toolset (`dotnet tool install --global wix`).
