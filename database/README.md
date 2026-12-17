# Base de datos

SQL Server (Express sirve para producción hasta 10 GB por base de datos).

## Orden de ejecución

1. `schema/01_Estados.sql` a `schema/09_PickUp.sql`, en orden.
2. `seed/01_Catalogos.sql`: estados, tipos de empresa, roles, permisos y la matriz rol-permiso.
3. `seed/02_Plantillas.sql`: plantillas de correo para los avisos de reservas (español e inglés).
4. `schema/99_Validacion.sql`: debe devolver 31 tablas.

Los scripts de `seed/` se pueden ejecutar más de una vez: solo insertan lo que falta.

Si se usa `sqlcmd`, agregar `-I` (activa `QUOTED_IDENTIFIER`, que los índices filtrados necesitan). SSMS ya lo trae activo.

## Cambios respecto a los scripts originales

- `05_Operacion.sql`, `CK_OperationCalendar_AtLeastOneDay`: SQL Server no permite sumar columnas `BIT`, así que la tabla `OperationCalendar` (y por eso también `OperationCalendarException`) no se creaba. Ahora cada día se convierte a `INT` antes de sumar. La regla es la misma: al menos un día de operación.

## Bases ya creadas con los scripts viejos

Ejecutar `schema/99_Validacion.sql`. Si devuelve 26, faltan `OperationCalendar` y `OperationCalendarException`: ejecutar otra vez `schema/05_Operacion.sql` (solo crea lo que falta) y luego `06` y `07`.

## Actualizar una base existente al bloque 8 (pagos entre aliados)

`schema/08_Pagos_y_Liquidaciones.sql` agrega modalidad de pago, crédito entre aliados, comisión por tour, política de cancelación y liquidaciones. Solo agrega columnas y tablas, así que se puede correr sobre una base con datos:

1. Ejecutar `schema/08_Pagos_y_Liquidaciones.sql`.
2. Ejecutar otra vez `seed/01_Catalogos.sql` (da al administrador de empresa el permiso `commission.update` para conciliar liquidaciones).
3. `schema/99_Validacion.sql` debe devolver 31.

Las reservas que ya existían quedan como "pago total el día del tour", que es como funcionaban antes.

## Bloque 9: pick up (aprobado 2026-12-17)

`schema/09_PickUp.sql` solo agrega columnas, se puede ejecutar más de una vez y no cambia datos existentes:

- `Tour.OffersPickup`: si el tour incluye pick up (por defecto no).
- `Reservation`: `PickupType` (`BRANCH` donde siempre, `CUSTOM` otro lugar, `OWN_WAY` llega por su cuenta), `PickupAddress` (copia de la dirección al reservar), `PickupNotes` y `PickupTime` (la pone la operadora al confirmar). Las reservas anteriores quedan con `NULL`.

En una base que ya existe: ejecutar `schema/09_PickUp.sql` y otra vez `seed/02_Plantillas.sql` (agrega el pick up a los correos de reserva nueva, modificada y confirmada).

La dirección de empresas y sucursales ya existía en la base; ahora la aplicación la pide como obligatoria al crear o editar.
