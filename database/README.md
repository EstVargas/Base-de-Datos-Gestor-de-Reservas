# Base de datos

SQL Server (Express sirve para producción hasta 10 GB por base de datos).

## Orden de ejecución

1. `schema/01_Estados.sql` a `schema/07_Historial.sql`, en orden.
2. `seed/01_Catalogos.sql`: estados, tipos de empresa, roles, permisos y la matriz rol-permiso.
3. `seed/02_Plantillas.sql`: plantillas de correo para los avisos de reservas (español e inglés).
4. `schema/99_Validacion.sql`: debe devolver 28 tablas.

Los scripts de `seed/` se pueden ejecutar más de una vez: solo insertan lo que falta.

Si se usa `sqlcmd`, agregar `-I` (activa `QUOTED_IDENTIFIER`, que los índices filtrados necesitan). SSMS ya lo trae activo.

## Cambios respecto a los scripts originales

- `05_Operacion.sql`, `CK_OperationCalendar_AtLeastOneDay`: SQL Server no permite sumar columnas `BIT`, así que la tabla `OperationCalendar` (y por eso también `OperationCalendarException`) no se creaba. Ahora cada día se convierte a `INT` antes de sumar. La regla es la misma: al menos un día de operación.

## Bases ya creadas con los scripts viejos

Ejecutar `schema/99_Validacion.sql`. Si devuelve 26, faltan `OperationCalendar` y `OperationCalendarException`: ejecutar otra vez `schema/05_Operacion.sql` (solo crea lo que falta) y luego `06` y `07`.
