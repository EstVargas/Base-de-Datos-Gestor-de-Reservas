# Base de datos

SQL Server (Express sirve para producción hasta 10 GB por base de datos).

## Orden de ejecución

1. `schema/01_Estados.sql` a `schema/07_Historial.sql`, en orden, y luego los bloques aprobados después, también en orden: `schema/08_Pagos_y_Liquidaciones.sql`, `schema/09_PickUp.sql`, `schema/10_Incluye.sql`, `schema/11_Reservas_Directas.sql` y `schema/12_Webs_Conectadas.sql`.
2. `seed/01_Catalogos.sql`: estados, tipos de empresa, roles, permisos y la matriz rol-permiso.
3. `seed/02_Plantillas.sql`: plantillas de correo para los avisos de reservas (español e inglés).
4. `schema/99_Validacion.sql`: debe devolver 36 tablas (las 28 originales, 3 del bloque 8, 2 del bloque 10 y 3 del bloque 12).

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

## Bloque 10: lo que incluyen los tours (aprobado 2026-12-17)

`schema/10_Incluye.sql` solo agrega tablas y se puede ejecutar más de una vez:

- `InclusionItem`: la lista propia de cada operadora (por ejemplo Guía, Entradas, Binoculares). No hay lista fija ni sugerida.
- `TourInclusion`: lo que incluye cada tour, de esa lista, con un detalle opcional ("8 unidades").

Solo el administrador de la empresa maneja la lista y marca lo que incluye cada tour (permiso nuevo `tour.includes`). También puede crear, editar y eliminar tours y sus horarios. En una base que ya existe: ejecutar `schema/10_Incluye.sql` y otra vez `seed/01_Catalogos.sql`.

Los scripts de `schema/` se ejecutan en orden de nombre (01 a 12), sin `99_Validacion.sql`.

## Alianzas con aceptación

No cambia el esquema: solo agrega los estados `PENDING` y `REJECTED` al catálogo `AllianceStatus`. En una base que ya existe hay que ejecutar otra vez `seed/01_Catalogos.sql` antes de usar la versión nueva de la API (el instalador del servidor lo hace solo). Las alianzas que ya existían siguen activas.

## Administrador de la operadora confirma reservas (2026-12-29)

No cambia el esquema: solo da al administrador de empresa los permisos `reservation.confirm` y `reservation.reject`. La API solo los acepta si su empresa es la operadora del tour. En una base que ya existe: ejecutar otra vez `seed/01_Catalogos.sql` (el instalador del servidor lo hace solo).

## Avisos al cliente y de no show

No cambia el esquema: `seed/02_Plantillas.sql` agrega las plantillas de los correos al cliente (confirmada, cambio de hora de pick up, cancelada y no show) y la de no show para la reservante. En una base que ya existe hay que ejecutar otra vez `seed/02_Plantillas.sql`; sin esas plantillas los avisos nuevos no se crean (el instalador del servidor lo hace solo).

## Bloque 11: reservas directas de la operadora (aprobado 2026-12-29)

`schema/11_Reservas_Directas.sql` hace opcional la columna `Reservation.AllianceId`. No cambia datos y se puede ejecutar más de una vez:

- Con alianza: como siempre, la reserva es de la empresa reservante. Ahora también la puede crear la operadora a nombre de ella.
- Sin alianza (`NULL`): reserva directa de la operadora (walk-in). `BranchId` es una sucursal de la operadora, no hay comisión y no entra en las cuentas entre aliados.

En una base que ya existe: ejecutar `schema/11_Reservas_Directas.sql` y otra vez `seed/01_Catalogos.sql` (da al rol Operador los permisos para crear, editar y cancelar reservas). Quien ya tenía la sesión abierta debe volver a entrar para recibir los permisos.

## Bloque 12: webs conectadas (aprobado 2026-12-30)

`schema/12_Webs_Conectadas.sql` solo agrega tablas y se puede ejecutar más de una vez:

- `WebsiteConnection`: cada web de una empresa, con la huella de su dirección privada (la clave no se guarda), la sucursal de sus reservas y cómo pagan sus clientes.
- `WebsiteProduct`: qué tour, y si hace falta qué horario, es cada producto de la web.
- `WebsiteBooking`: cada reserva recibida, tal como llegó. Es el origen de la reserva creada, o queda para revisar si no se pudo crear.

En una base que ya existe: ejecutar `schema/12_Webs_Conectadas.sql` y otra vez `seed/01_Catalogos.sql` (da al administrador de empresa el permiso `settings.integrations`). Quien ya tenía la sesión abierta debe volver a entrar.
