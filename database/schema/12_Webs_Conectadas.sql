-- ============================================================
-- BLOQUE 12: WEBS CONECTADAS
-- Aprobado 2026-12-30. Solo agrega tablas: no cambia ni borra datos existentes.
-- Se puede ejecutar más de una vez (solo crea lo que falta).
-- La web de una empresa envía cada reserva a una dirección privada y el sistema la crea.
-- Lo que no se puede crear (falta un dato, no hay cupo...) queda en WebsiteBooking para revisar: nada se pierde.
-- ============================================================

-- 12.1 WebsiteConnection: una web de la empresa.
-- KeyHash: huella SHA-256 de la clave de la dirección privada; la clave no se guarda.
-- BranchId: sucursal a la que quedan las reservas de esa web.
-- PaymentMode: cómo pagan los clientes de esa web. PAID_ONLINE es solo para operadoras (el cliente ya le pagó a ella en
-- su web); las demás son las de Reservation.PaymentMode.
-- DateOrder: cómo leer fechas como 05/01/2027 (DMY = día primero, MDY = mes primero).
-- FieldMap: JSON con el nombre que usa la web para cada dato, cuando no se reconoce solo.
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'WebsiteConnection' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.WebsiteConnection (
        WebsiteConnectionId UNIQUEIDENTIFIER NOT NULL,
        CompanyId           UNIQUEIDENTIFIER NOT NULL,
        BranchId            UNIQUEIDENTIFIER NOT NULL,
        Name                NVARCHAR(100)    NOT NULL,
        Url                 NVARCHAR(500)    NULL,
        KeyHash             NVARCHAR(64)     NOT NULL,
        PaymentMode         NVARCHAR(20)     NOT NULL,
        DateOrder           NVARCHAR(3)      NOT NULL CONSTRAINT DF_WebsiteConnection_DateOrder DEFAULT 'DMY',
        FieldMap            NVARCHAR(4000)   NULL,
        IsActive            BIT              NOT NULL CONSTRAINT DF_WebsiteConnection_IsActive DEFAULT 1,
        CreatedAt           DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy           UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt           DATETIME2        NULL,
        UpdatedBy           UNIQUEIDENTIFIER NULL,
        DeletedAt           DATETIME2        NULL,
        DeletedBy           UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_WebsiteConnection PRIMARY KEY (WebsiteConnectionId),
        CONSTRAINT FK_WebsiteConnection_Company FOREIGN KEY (CompanyId)
            REFERENCES dbo.Company (CompanyId) ON DELETE NO ACTION,
        CONSTRAINT FK_WebsiteConnection_Branch FOREIGN KEY (BranchId)
            REFERENCES dbo.Branch (BranchId) ON DELETE NO ACTION,
        CONSTRAINT UX_WebsiteConnection_KeyHash UNIQUE (KeyHash),
        CONSTRAINT CK_WebsiteConnection_PaymentMode CHECK (PaymentMode IN ('FULL_AT_TOUR','PAID_ONLINE','COMMISSION_PREPAID','CREDIT')),
        CONSTRAINT CK_WebsiteConnection_DateOrder CHECK (DateOrder IN ('DMY','MDY'))
    );
    CREATE INDEX IX_WebsiteConnection_CompanyId ON dbo.WebsiteConnection (CompanyId);
    CREATE INDEX IX_WebsiteConnection_BranchId ON dbo.WebsiteConnection (BranchId);
END
GO

-- 12.2 WebsiteProduct: qué tour es cada producto de la web.
-- TourScheduleId NULL: el horario sale de la hora que manda la web, o del único horario activo del tour.
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'WebsiteProduct' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.WebsiteProduct (
        WebsiteProductId    UNIQUEIDENTIFIER NOT NULL,
        WebsiteConnectionId UNIQUEIDENTIFIER NOT NULL,
        ExternalProduct     NVARCHAR(200)    NOT NULL,
        TourId              UNIQUEIDENTIFIER NOT NULL,
        TourScheduleId      UNIQUEIDENTIFIER NULL,
        CreatedAt           DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy           UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt           DATETIME2        NULL,
        UpdatedBy           UNIQUEIDENTIFIER NULL,
        DeletedAt           DATETIME2        NULL,
        DeletedBy           UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_WebsiteProduct PRIMARY KEY (WebsiteProductId),
        CONSTRAINT FK_WebsiteProduct_Connection FOREIGN KEY (WebsiteConnectionId)
            REFERENCES dbo.WebsiteConnection (WebsiteConnectionId) ON DELETE NO ACTION,
        CONSTRAINT FK_WebsiteProduct_Tour FOREIGN KEY (TourId)
            REFERENCES dbo.Tour (TourId) ON DELETE NO ACTION,
        CONSTRAINT FK_WebsiteProduct_Schedule FOREIGN KEY (TourScheduleId)
            REFERENCES dbo.TourSchedule (TourScheduleId) ON DELETE NO ACTION
    );
    CREATE UNIQUE INDEX UX_WebsiteProduct_Connection_Product
        ON dbo.WebsiteProduct (WebsiteConnectionId, ExternalProduct) WHERE DeletedAt IS NULL;
    CREATE INDEX IX_WebsiteProduct_TourId ON dbo.WebsiteProduct (TourId);
END
GO

-- 12.3 WebsiteBooking: cada reserva recibida, con los datos tal como llegaron. Es el origen de la reserva creada.
-- Status: REVIEW (alguien debe revisarla), CREATED (tiene su reserva) o DISCARDED (se descartó a mano).
-- ExternalReference: número de la reserva en la web, o una huella de los datos si la web no lo manda. Evita duplicados.
-- PaidAmount: lo que el cliente ya le pagó a la operadora en su web; se resta del balance.
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'WebsiteBooking' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.WebsiteBooking (
        WebsiteBookingId    UNIQUEIDENTIFIER NOT NULL,
        WebsiteConnectionId UNIQUEIDENTIFIER NOT NULL,
        CompanyId           UNIQUEIDENTIFIER NOT NULL,
        ExternalReference   NVARCHAR(200)    NOT NULL,
        ExternalProduct     NVARCHAR(200)    NULL,
        Payload             NVARCHAR(MAX)    NOT NULL,
        ReceivedAt          DATETIME2        NOT NULL,
        Status              NVARCHAR(20)     NOT NULL,
        Issue               NVARCHAR(50)     NULL,
        IssueDetail         NVARCHAR(500)    NULL,
        ReservationId       UNIQUEIDENTIFIER NULL,
        PaidAmount          DECIMAL(18,2)    NULL,
        CreatedAt           DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy           UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt           DATETIME2        NULL,
        UpdatedBy           UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_WebsiteBooking PRIMARY KEY (WebsiteBookingId),
        CONSTRAINT FK_WebsiteBooking_Connection FOREIGN KEY (WebsiteConnectionId)
            REFERENCES dbo.WebsiteConnection (WebsiteConnectionId) ON DELETE NO ACTION,
        CONSTRAINT FK_WebsiteBooking_Company FOREIGN KEY (CompanyId)
            REFERENCES dbo.Company (CompanyId) ON DELETE NO ACTION,
        CONSTRAINT FK_WebsiteBooking_Reservation FOREIGN KEY (ReservationId)
            REFERENCES dbo.Reservation (ReservationId) ON DELETE NO ACTION,
        CONSTRAINT UX_WebsiteBooking_Connection_Reference UNIQUE (WebsiteConnectionId, ExternalReference),
        CONSTRAINT CK_WebsiteBooking_Status CHECK (Status IN ('REVIEW','CREATED','DISCARDED')),
        CONSTRAINT CK_WebsiteBooking_PaidAmount CHECK (PaidAmount IS NULL OR PaidAmount >= 0)
    );
    CREATE UNIQUE INDEX UX_WebsiteBooking_ReservationId ON dbo.WebsiteBooking (ReservationId) WHERE ReservationId IS NOT NULL;
    CREATE INDEX IX_WebsiteBooking_Company_Status ON dbo.WebsiteBooking (CompanyId, Status, ReceivedAt);
END
GO
