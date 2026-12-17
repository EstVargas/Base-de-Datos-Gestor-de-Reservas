-- ============================================================
-- BLOQUE 10: LO QUE INCLUYEN LOS TOURS
-- Aprobado 2026-12-17. Solo agrega tablas: no cambia ni borra datos existentes.
-- Se puede ejecutar más de una vez (solo crea lo que falta).
-- Cada operadora tiene su propia lista (no hay lista fija ni sugerida). Solo el administrador de la empresa la maneja
-- y marca lo que incluye cada tour (permiso tour.includes).
-- ============================================================

-- 10.1 InclusionItem: la lista de la empresa, por ejemplo Guía, Entradas, Transporte o Binoculares.
-- Quitar uno lo elimina lógicamente, y también de los tours que lo tenían.
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'InclusionItem' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.InclusionItem (
        InclusionItemId UNIQUEIDENTIFIER NOT NULL,
        CompanyId       UNIQUEIDENTIFIER NOT NULL,
        Name            NVARCHAR(100)    NOT NULL,
        CreatedAt       DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy       UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt       DATETIME2        NULL,
        UpdatedBy       UNIQUEIDENTIFIER NULL,
        DeletedAt       DATETIME2        NULL,
        DeletedBy       UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_InclusionItem PRIMARY KEY (InclusionItemId),
        CONSTRAINT FK_InclusionItem_Company FOREIGN KEY (CompanyId)
            REFERENCES dbo.Company (CompanyId) ON DELETE NO ACTION,
        CONSTRAINT CK_InclusionItem_Name CHECK (LEN(Name) > 0)
    );
    CREATE UNIQUE INDEX UX_InclusionItem_Company_Name ON dbo.InclusionItem (CompanyId, Name) WHERE DeletedAt IS NULL;
    CREATE INDEX IX_InclusionItem_CompanyId ON dbo.InclusionItem (CompanyId);
END
GO

-- 10.2 TourInclusion: lo que incluye un tour, de la lista de su operadora. Details es opcional, por ejemplo "8 unidades".
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'TourInclusion' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.TourInclusion (
        TourInclusionId UNIQUEIDENTIFIER NOT NULL,
        TourId          UNIQUEIDENTIFIER NOT NULL,
        InclusionItemId UNIQUEIDENTIFIER NOT NULL,
        Details         NVARCHAR(200)    NULL,
        CreatedAt       DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy       UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt       DATETIME2        NULL,
        UpdatedBy       UNIQUEIDENTIFIER NULL,
        DeletedAt       DATETIME2        NULL,
        DeletedBy       UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_TourInclusion PRIMARY KEY (TourInclusionId),
        CONSTRAINT FK_TourInclusion_Tour FOREIGN KEY (TourId)
            REFERENCES dbo.Tour (TourId) ON DELETE NO ACTION,
        CONSTRAINT FK_TourInclusion_Item FOREIGN KEY (InclusionItemId)
            REFERENCES dbo.InclusionItem (InclusionItemId) ON DELETE NO ACTION
    );
    CREATE UNIQUE INDEX UX_TourInclusion_Tour_Item ON dbo.TourInclusion (TourId, InclusionItemId) WHERE DeletedAt IS NULL;
    CREATE INDEX IX_TourInclusion_InclusionItemId ON dbo.TourInclusion (InclusionItemId);
END
GO
