-- ============================================================
-- BLOQUE 9: PICK UP DE LAS RESERVAS Y CARACTERÍSTICAS DE LOS TOURS
-- Aprobado 2026-12-17. Solo agrega columnas y una tabla: no cambia ni borra datos existentes.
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

-- 9.2 TourFeature: lo que incluye un tour, decidido por quien lo crea.
--   Code: PICKUP (recogida en el hotel; activa el pick up al reservar), TRANSPORT, FOOD, DRINKS, EQUIPMENT,
--         GUIDE, ENTRANCE_FEES, INSURANCE, PHOTOS. La lista vive en la aplicación para poder crecer sin tocar la base.
--         CUSTOM: una característica propia de la operadora; Name dice cuál es (por ejemplo "Kayak"). Puede haber varias.
--   Details: texto libre opcional, por ejemplo "Almuerzo típico" o "Casco y chaleco".
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'TourFeature' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.TourFeature (
        TourFeatureId UNIQUEIDENTIFIER NOT NULL,
        TourId        UNIQUEIDENTIFIER NOT NULL,
        Code          NVARCHAR(50)     NOT NULL,
        Name          NVARCHAR(100)    NULL,
        Details       NVARCHAR(500)    NULL,
        CreatedAt     DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy     UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt     DATETIME2        NULL,
        UpdatedBy     UNIQUEIDENTIFIER NULL,
        DeletedAt     DATETIME2        NULL,
        DeletedBy     UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_TourFeature PRIMARY KEY (TourFeatureId),
        CONSTRAINT FK_TourFeature_Tour FOREIGN KEY (TourId)
            REFERENCES dbo.Tour (TourId) ON DELETE NO ACTION,
        CONSTRAINT CK_TourFeature_CustomName CHECK ((Code = 'CUSTOM' AND Name IS NOT NULL AND LEN(Name) > 0) OR (Code <> 'CUSTOM' AND Name IS NULL))
    );
    -- Cada característica de la lista una sola vez por tour; las propias (CUSTOM) pueden ser varias.
    CREATE UNIQUE INDEX UX_TourFeature_Tour_Code ON dbo.TourFeature (TourId, Code) WHERE DeletedAt IS NULL AND Code <> 'CUSTOM';
    CREATE INDEX IX_TourFeature_TourId ON dbo.TourFeature (TourId);
END
GO
