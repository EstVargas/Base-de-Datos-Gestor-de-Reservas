# Gestor de Reservas

Plataforma SaaS multiempresa para que Empresas Reservantes reserven tours de Operadoras.
El plan del MVP, las reglas de negocio y el registro de decisiones están en el documento del plan del proyecto.

## Estructura

| Carpeta | Contenido |
| --- | --- |
| `database/` | Scripts del esquema (28 tablas) y datos iniciales. Ver `database/README.md`. |
| `docs/` | Especificación y modelos (Word y PDF). |
| `src/backend/` | API en .NET 10 con Clean Architecture. |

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

Al arrancar, si no existe ningún Super Administrador, se crea con esos datos. Después se pueden borrar los dos valores `Bootstrap`.

- Salud: `GET /health`
- Documento OpenAPI (solo en Development): `GET /openapi/v1.json`
- Login: `POST /api/auth/login` con `{ "email": "...", "password": "..." }`
- Renovar sesión: `POST /api/auth/refresh` con `{ "refreshToken": "..." }`
- Usuario actual: `GET /api/me`

## Pruebas

Necesitan Docker (levantan SQL Server Express y ejecutan los scripts reales de `database/`).

```bash
cd src/backend
dotnet test
```

## Licencias

Todas las dependencias son MIT o Apache 2.0, aptas para un producto comercial. No usar MediatR, AutoMapper, FluentAssertions 8+ ni MassTransit 9+, que hoy requieren licencia paga.
