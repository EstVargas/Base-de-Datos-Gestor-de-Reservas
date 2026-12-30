# Gestor de Reservas

Plataforma SaaS multiempresa para que Empresas Reservantes reserven tours de Operadoras.
El plan del MVP, las reglas de negocio y el registro de decisiones están en el documento del plan del proyecto.

## Estructura

| Carpeta | Contenido |
| --- | --- |
| `database/` | Scripts del esquema (36 tablas) y datos iniciales. Ver `database/README.md`. |
| `docs/` | Especificación y modelos (Word y PDF). |
| `src/backend/` | API en .NET 10 con Clean Architecture. |
| `src/frontend/` | Aplicación web en React y TypeScript (español e inglés). |

Backend:

- `GestorReservas.Domain`: entidades y reglas, sin dependencias.
- `GestorReservas.Application`: casos de uso e interfaces.
- `GestorReservas.Infrastructure`: Entity Framework Core sobre el esquema existente, contraseñas y tokens.
- `GestorReservas.Api`: endpoints REST, JWT y permisos.
- `tests/GestorReservas.Tests`: pruebas unitarias y de integración contra un SQL Server real en Docker.

## Ejecutar la API en tu computadora

Requisitos: .NET SDK 10 y la base creada según `database/README.md`.

```bash
cd src/backend
dotnet user-secrets init --project src/GestorReservas.Api
dotnet user-secrets set --project src/GestorReservas.Api "ConnectionStrings:GestorReservas" "Server=localhost;Database=GestorReservas;Trusted_Connection=True;TrustServerCertificate=True"
dotnet user-secrets set --project src/GestorReservas.Api "Jwt:SigningKey" "<una clave larga y aleatoria de al menos 32 caracteres>"
dotnet user-secrets set --project src/GestorReservas.Api "Bootstrap:SuperAdminEmail" "tu@correo.com"
dotnet user-secrets set --project src/GestorReservas.Api "Bootstrap:SuperAdminPassword" "<contraseña inicial>"
dotnet run --project src/GestorReservas.Api
```

Para que los avisos de reservas salgan por correo (opcional; sin esto solo se anotan en el log):

```bash
dotnet user-secrets set --project src/GestorReservas.Api "Smtp:Host" "smtp.gmail.com"
dotnet user-secrets set --project src/GestorReservas.Api "Smtp:User" "tu@gmail.com"
dotnet user-secrets set --project src/GestorReservas.Api "Smtp:Password" "<contraseña de aplicación>"
```

Al arrancar, si no existe ningún Super Administrador, se crea con esos datos. Después se pueden borrar los dos valores `Bootstrap`.

Con la API corriendo, abrir **http://localhost:5135/scalar** en el navegador: lista todos los endpoints y permite probarlos.
Primero llamar a `POST /api/auth/login` y copiar el `accessToken` en la sección de autenticación (Bearer).

| Área | Rutas |
| --- | --- |
| Sesión | `POST /api/auth/login`, `POST /api/auth/refresh`, `GET /api/me`, `POST /api/me/password` |
| Empresas y sucursales | `/api/companies`, `/api/companies/{id}/branches`, `/api/branches/{id}` |
| Usuarios y permisos | `/api/users`, `/api/users/{id}/role`, `/api/users/{id}/permissions/{codigo}` |
| Alianzas | `/api/alliances` |
| Tours y horarios | `/api/tours`, `/api/tours/{id}/schedules`, `/api/schedules/{id}`, `/api/schedules/{id}/exceptions` |
| Disponibilidad | `GET /api/tours/{id}/availability?from=AAAA-MM-DD&to=AAAA-MM-DD` |
| Reservas | `/api/reservations`, más `/confirm`, `/reject`, `/cancel`, `/complete`, `/no-show` |
| Reportes | `GET /api/reports/daily-operations?date=AAAA-MM-DD` (operaciones del día de la operadora) |
| Webs conectadas | `POST /api/web/{clave}` (la llama la web de la empresa), `/api/companies/{id}/websites`, `/api/websites/{id}`, `/api/companies/{id}/web-bookings`, `/api/web-bookings/{id}/create`, `/resolve` |
| Administración | `GET /api/catalogs` (roles y permisos), `GET /api/audit` (bitácora) |
| Salud | `GET /health` |

Flujo mínimo para probar: el Super Admin crea una operadora y una reservante con sus sucursales y usuarios; el administrador de la operadora propone la alianza; el administrador de la reservante la acepta; el operador crea un tour, le agrega un horario y lo publica (`status` = `ACTIVE`); el agente consulta disponibilidad y reserva; el operador confirma. El operador también puede reservar: directo (walk-in) o a nombre de una empresa aliada.

## Ejecutar la aplicación web

Requisitos: Node.js 22 LTS y la API corriendo (sección anterior).

```bash
cd src/frontend
npm install
npm run dev
```

Abrir **http://localhost:5173**. Vite reenvía las llamadas `/api` a la API en `http://localhost:5135`, así que no hace falta configurar CORS. Si la API corre en otra dirección: `API_URL=http://localhost:5000 npm run dev` (en PowerShell, `$env:API_URL="http://localhost:5000"; npm run dev`).

- Cada usuario ve solo las pantallas de sus permisos; el servidor igual valida cada llamada.
- Los textos están en `src/i18n/es.json` y `src/i18n/en.json`. Español es el idioma por defecto y cada usuario puede cambiarlo. Agregar un idioma es agregar un archivo y una línea en `src/i18n/index.ts`.
- `npm run build` deja la versión de producción en `dist/`. Cómo publicarla junto con la API es parte del paso 4 del plan.

## Pruebas

Necesitan Docker (levantan SQL Server Express y ejecutan los scripts reales de `database/`).

```bash
cd src/backend
dotnet test
```

## Instalar en un servidor

Ver [deploy/README.md](deploy/README.md): un solo comando instala SQL Server Express, la API, la web con HTTPS y los respaldos diarios con Docker.

## Licencias

Todas las dependencias son MIT o Apache 2.0, aptas para un producto comercial (backend: .NET, EF Core, Scalar, MailKit, xUnit, Testcontainers; web: React, React Router, TanStack Query, React Hook Form, Zod, i18next, Vite; servidor: Docker Engine y Caddy, Apache 2.0). SQL Server Express es gratis en producción. No usar MediatR, AutoMapper, FluentAssertions 8+ ni MassTransit 9+, que hoy requieren licencia paga.
