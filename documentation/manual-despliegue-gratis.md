# Guía de Despliegue Gratis (Render y Herramientas Complementarias)

Esta guía te permite publicar **Infrastructure Control Center** gratis en Internet para que **cualquier servidor o VM (Azure, AWS, Proxmox, Linux o Windows)** se conecte sin depender de tu PC encendida ni abrir puertos en tu router.

---

## Arquitectura gratuita recomendada

| Componente | Servicio gratuito recomendado | Plan / Límite gratuito típico |
|---|---|---|
| **Base de datos PostgreSQL** | **Neon** (`neon.tech`) o **Supabase** (`supabase.com`) | PostgreSQL gestionado gratis con SSL (sin caducidad de 90 días) |
| **Backend API (.NET Docker)** | **Render** (`render.com`) — Web Service | Tier Free (Docker, HTTPS automático + `/health`) |
| **Frontend React (SPA)** | **Render Static Site**, **Cloudflare Pages** o **Vercel** | 100% gratis con CDN global y HTTPS |
| **Caché Redis (opcional)** | **Upstash** (`upstash.com`) | Tier Free serverless Redis |
| **Cola RabbitMQ (opcional)** | **CloudAMQP** (`cloudamqp.com`) | Plan Little Lemur gratis |
| **Red privada / VPN para hosts internos** | **NetBird** (`netbird.io`) o **Cloudflare Tunnel** (`cloudflared`) | Conecta nodos detrás de NAT/CGNAT sin abrir puertos |

> Nota sobre el plan Free de Render: los Web Services gratuitos en Render entran en reposo tras ~15 min sin tráfico HTTP y despiertan en ~20–40 s al recibir la primera petición (o si tienes al menos 1 agente enviando heartbeat cada 60 s, se mantiene activo con frecuencia). Para 24/7 sin suspensión, también puedes usar Oracle Cloud Always Free (VM ARM gratuita) o Koyeb/Fly.

---

## Paso 1: Crear base de datos PostgreSQL gratuita en Neon

1. Entra a **neon.tech**, crea un proyecto llamado `infracontrol` y copia el *Connection String* formato ADO.NET/.NET (`Host=...;Database=...;Username=...;Password=...;Ssl Mode=Require;Trust Server Certificate=true`).

## Paso 2: Subir el repositorio a GitHub y desplegar en Render

El repositorio ya incluye [render.yaml](../render.yaml) y [infrastructure/docker/render.backend.Dockerfile](../infrastructure/docker/render.backend.Dockerfile) (que empaqueta tanto el backend como `/app/agents` para descargar `linux.sh`, `windows.ps1` y los binarios directamente desde Render).

1. Sube la carpeta del proyecto a un repositorio en **GitHub**.
2. En **Render Dashboard → New + → Blueprint**, selecciona tu repositorio (detectará `render.yaml` automáticamente) o crea los 2 servicios manualmente:
   - **Backend (`Web Service` - Docker):**
     - Dockerfile Path: `infrastructure/docker/render.backend.Dockerfile`
     - Docker Context: `.`
     - Health Check Path: `/health`
     - Variables de entorno:
       - `ASPNETCORE_ENVIRONMENT`: `Production`
       - `ConnectionStrings__DefaultConnection`: *(tu cadena de Neon PostgreSQL)*
       - `Security__JwtSecret`: *(mínimo 32 caracteres aleatorios)*
       - `Security__EncryptionKey`: *(32 bytes Base64 generados con `openssl rand -base64 32`)*
       - `Security__AllowedOrigins`: `https://tu-frontend.onrender.com` (o `*` / tu dominio Cloudflare Pages / Vercel)
       - `Seed__AdminUsername`: `superadmin`
       - `Seed__AdminEmail`: `tu-correo@dominio.com`
       - `Seed__AdminPassword`: *(contraseña segura de 12+ caracteres)*
   - **Frontend (`Static Site`):**
     - Root Directory: `./frontend`
     - Build Command: `npm ci && npm run build`
     - Publish Directory: `dist`
     - Rewrite Rule: `/* -> /index.html`
     - Variable de entorno:
       - `VITE_API_BASE_URL`: `https://tu-backend.onrender.com` *(la URL que te asigne Render al backend)*

## Paso 3: Conectar tus VMs (Azure, AWS, Proxmox, locales)

1. Abre tu nueva URL pública (ej. `https://tu-frontend.onrender.com`).
2. Entra a **Operaciones → Agentes → Instalar nuevo agente**.
3. En **IP o URL del servidor InfraControl**, escribe la URL de tu backend en Render:
   `https://tu-backend.onrender.com`
4. Genera tu token, descarga el `.sh` (o copia el comando `windows.ps1`) y ejecútalo en cualquier VM de Azure, AWS, Proxmox o local.
