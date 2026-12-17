-- ============================================================
-- BLOQUE 9: PICK UP DE LAS RESERVAS
-- Aprobado 2026-12-17. Solo agrega columnas: no cambia ni borra datos existentes.
-- Se puede ejecutar más de una vez (solo crea lo que falta).
-- ============================================================

-- 9.1 Reservation: dónde y a qué hora se recoge al cliente.
--   PickupType  BRANCH   se recoge en la dirección de la sucursal que reserva (por ejemplo el hotel), "donde siempre".
--               CUSTOM   se recoge en otra dirección que escribe quien reserva.
--               OWN_WAY  el cliente llega por su cuenta a la oficina de la operadora (también para tours sin pick up).
--               NULL     reservas hechas antes de este bloque.
--   PickupAddress  copia de la dirección al reservar (como el precio): no cambia si la sucursal se muda.
--   PickupTime     hora local del pick up. La pone la operadora al confirmar; es anterior a la hora del tour.
IF COL_LENGTH('dbo.Reservation', 'PickupType') IS NULL
    ALTER TABLE dbo.Reservation ADD PickupType NVARCHAR(20) NULL;
IF COL_LENGTH('dbo.Reservation', 'PickupAddress') IS NULL
    ALTER TABLE dbo.Reservation ADD PickupAddress NVARCHAR(500) NULL;
IF COL_LENGTH('dbo.Reservation', 'PickupNotes') IS NULL
    ALTER TABLE dbo.Reservation ADD PickupNotes NVARCHAR(500) NULL;
IF COL_LENGTH('dbo.Reservation', 'PickupTime') IS NULL
    ALTER TABLE dbo.Reservation ADD PickupTime TIME NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Reservation_PickupType')
    ALTER TABLE dbo.Reservation ADD CONSTRAINT CK_Reservation_PickupType CHECK (
        PickupType IS NULL
        OR PickupType = 'OWN_WAY'
        OR (PickupType IN ('BRANCH','CUSTOM') AND PickupAddress IS NOT NULL));
GO

-- 9.2 Tour: si el tour incluye pick up. Lo decide quien crea el tour; con 0 el cliente llega por su cuenta a la oficina.
IF COL_LENGTH('dbo.Tour', 'OffersPickup') IS NULL
    ALTER TABLE dbo.Tour ADD OffersPickup BIT NOT NULL CONSTRAINT DF_Tour_OffersPickup DEFAULT 0;
GO
