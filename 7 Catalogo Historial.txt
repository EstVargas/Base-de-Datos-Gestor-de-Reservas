-- ============================================================
-- BLOQUE 7: HISTORIAL
-- ============================================================

-- 7.1 ReservationStatusHistory
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ReservationStatusHistory' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.ReservationStatusHistory (
        ReservationStatusHistoryId UNIQUEIDENTIFIER NOT NULL,
        ReservationId              UNIQUEIDENTIFIER NOT NULL,
        PreviousStatusId           UNIQUEIDENTIFIER NULL,
        NewStatusId                UNIQUEIDENTIFIER NOT NULL,
        ChangedBy                  UNIQUEIDENTIFIER NOT NULL,
        ChangedAt                  DATETIME2        NOT NULL,
        Notes                      NVARCHAR(1000)   NULL,
        CreatedAt                  DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy                  UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt                  DATETIME2        NULL,  -- siempre NULL (append-only)
        UpdatedBy                  UNIQUEIDENTIFIER NULL,  -- siempre NULL (append-only)
        CONSTRAINT PK_ReservationStatusHistory PRIMARY KEY (ReservationStatusHistoryId),
        CONSTRAINT FK_RSH_Reservation FOREIGN KEY (ReservationId)
            REFERENCES dbo.Reservation (ReservationId) ON DELETE NO ACTION,
        CONSTRAINT FK_RSH_PreviousStatus FOREIGN KEY (PreviousStatusId)
            REFERENCES dbo.ReservationStatus (ReservationStatusId) ON DELETE NO ACTION,
        CONSTRAINT FK_RSH_NewStatus FOREIGN KEY (NewStatusId)
            REFERENCES dbo.ReservationStatus (ReservationStatusId) ON DELETE NO ACTION,
        CONSTRAINT FK_RSH_ChangedBy FOREIGN KEY (ChangedBy)
            REFERENCES dbo.[User] (UserId) ON DELETE NO ACTION
    );
    CREATE INDEX IX_RSH_ReservationId_ChangedAt
        ON dbo.ReservationStatusHistory (ReservationId, ChangedAt DESC);
    CREATE INDEX IX_RSH_PreviousStatusId_ChangedAt
        ON dbo.ReservationStatusHistory (PreviousStatusId, ChangedAt);
    CREATE INDEX IX_RSH_NewStatusId_ChangedAt
        ON dbo.ReservationStatusHistory (NewStatusId, ChangedAt);
    CREATE INDEX IX_RSH_ChangedBy_ChangedAt
        ON dbo.ReservationStatusHistory (ChangedBy, ChangedAt DESC);
END
GO

-- 7.2 PriceHistory
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'PriceHistory' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.PriceHistory (
        PriceHistoryId UNIQUEIDENTIFIER NOT NULL,
        TourScheduleId UNIQUEIDENTIFIER NOT NULL,
        PreviousPrice  DECIMAL(18,2)    NULL,
        NewPrice       DECIMAL(18,2)    NOT NULL,
        CurrencyCode   NVARCHAR(3)      NOT NULL,
        EffectiveFrom  DATETIME2        NOT NULL,
        ChangedBy      UNIQUEIDENTIFIER NOT NULL,
        Reason         NVARCHAR(500)    NULL,
        CreatedAt      DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy      UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt      DATETIME2        NULL,  -- siempre NULL (append-only)
        UpdatedBy      UNIQUEIDENTIFIER NULL,  -- siempre NULL (append-only)
        CONSTRAINT PK_PriceHistory PRIMARY KEY (PriceHistoryId),
        CONSTRAINT FK_PH_TourSchedule FOREIGN KEY (TourScheduleId)
            REFERENCES dbo.TourSchedule (TourScheduleId) ON DELETE NO ACTION,
        CONSTRAINT FK_PH_ChangedBy FOREIGN KEY (ChangedBy)
            REFERENCES dbo.[User] (UserId) ON DELETE NO ACTION,
        CONSTRAINT CK_PH_NewPrice CHECK (NewPrice >= 0),
        CONSTRAINT CK_PH_PreviousPrice CHECK (PreviousPrice IS NULL OR PreviousPrice >= 0),
        CONSTRAINT CK_PH_Currency CHECK (LEN(CurrencyCode) = 3)
    );
    CREATE INDEX IX_PH_TourScheduleId_EffectiveFrom
        ON dbo.PriceHistory (TourScheduleId, EffectiveFrom DESC);
    CREATE INDEX IX_PH_ChangedBy_CreatedAt
        ON dbo.PriceHistory (ChangedBy, CreatedAt DESC);
    CREATE INDEX IX_PH_CreatedAt
        ON dbo.PriceHistory (CreatedAt);
END
GO