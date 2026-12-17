# Guía de Ejecución y Verificación — Fase 1 (Fundamentos)

## 1. Requisitos Previos Verificados

- **.NET SDK:** `9.0.321` (se incluye `backend/nuget.config` local apuntando a `nuget.org` para evitar bloqueos de feeds privados).
- **Node.js / npm:** `v24.12.0` / `npm 11.6.2`.
- **Docker & Docker Compose:** `Docker 29.5.2` / `Compose v5.1.3`.

## 2. Ejecución con Docker Compose (Recomendado para entorno completo)

1. Copiar variables de entorno:
   ```powershell
   Copy-Item .env.example .env
   ```
   Edita `.env` para establecer tus contraseñas y claves (`ICC_JWT_SECRET` >= 32 chars, `ICC_ENCRYPTION_KEY`, `POSTGRES_PASSWORD`).
2. Levantar servicios base (`postgres`, `rabbitmq`, `redis`, `backend`, `frontend`, `nginx`):
   ```powershell
   docker compose up -d --build
   ```
3. Acceder a:
   - **Portal Web (SPA React):** `http://localhost`
   - **Swagger / OpenAPI:** `http://localhost/swagger`
   - **RabbitMQ Management:** `http://localhost:15672`

## 3. Ejecución Nativa en Desarrollo (Sin Docker)

### Backend (requiere PostgreSQL activo en `localhost:5432` o cadena de conexión propia)
```powershell
cd backend
dotnet restore --configfile nuget.config
dotnet test --no-restore
dotnet run --project API
```

### Frontend React + Vite
```powershell
cd frontend
npm install
npm test
npm run build
npm run dev
```
Abrir `http://localhost:5173`.

## 4. Credenciales Iniciales del Seed

Si la tabla `Users` está vacía al arrancar, `DatabaseSeeder` crea automáticamente:
- **Organización:** `Organización Principal`
- **Proyecto / Entornos:** `CORE` (`PROD`, `STG`, `DEV`)
- **Roles del sistema:** `Superadministrador`, `Administrador`, `Operador`, `Auditor`, `Desarrollador`
- **32 permisos granulares** (`infrastructure.view` .. `settings.manage`)
- **Usuario inicial:** `superadmin` (`admin@infracontrol.local`) / contraseña configurada en `Seed:AdminPassword` (`Admin#ChangeMe2026!` en desarrollo; **cambiar obligatoriamente en producción**).

## 5. Verificación Responsive

El layout (`AppLayout`, `Sidebar`, `MobileNavigation`, `ResponsiveTable`, `ResponsiveDataGrid`, `FilterPanel`, `ResponsiveModal`) adapta automáticamente tarjetas, tablas en tarjetas móviles, menú lateral colapsable en tablet y drawer móvil sin desbordamiento horizontal en `320px`, `375px`, `430px`, `768px`, `1024px`, `1366px`, `1440px` y `1920px`.
