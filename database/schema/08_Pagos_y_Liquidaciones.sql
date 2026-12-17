-- ============================================================
-- BLOQUE 8: PAGOS ENTRE ALIADOS, CRÉDITO, POLÍTICA DE CANCELACIÓN Y LIQUIDACIONES
-- Aprobado 2026-12-10. Solo agrega columnas y tablas: no cambia ni borra datos existentes.
-- Se puede ejecutar más de una vez (solo crea lo que falta).
-- ============================================================

-- 8.1 Alliance: crédito y período de liquidación
IF COL_LENGTH('dbo.Alliance', 'CreditEnabled') IS NULL
    ALTER TABLE dbo.Alliance ADD CreditEnabled BIT NOT NULL CONSTRAINT DF_Alliance_CreditEnabled DEFAULT 0;
IF COL_LENGTH('dbo.Alliance', 'CreditLimit') IS NULL
    ALTER TABLE dbo.Alliance ADD CreditLimit DECIMAL(18,2) NULL;
-- Moneda de la alianza (decisión 2026-12-10, solo el Super Admin la cambia):
--   FIXED          todo en la moneda de la alianza (CurrencyCode); solo se reservan tours en esa moneda.
--   EXCHANGE_RATE  se mezclan la moneda de la alianza y SecondaryCurrencyCode, convertidas con ExchangeRate
--                  (unidades de CurrencyCode por 1 unidad de SecondaryCurrencyCode). Saldos y liquidaciones van en CurrencyCode.
IF COL_LENGTH('dbo.Alliance', 'CurrencyMode') IS NULL
    ALTER TABLE dbo.Alliance ADD CurrencyMode NVARCHAR(20) NOT NULL CONSTRAINT DF_Alliance_CurrencyMode DEFAULT 'FIXED';
IF COL_LENGTH('dbo.Alliance', 'SecondaryCurrencyCode') IS NULL
    ALTER TABLE dbo.Alliance ADD SecondaryCurrencyCode NVARCHAR(3) NULL;
IF COL_LENGTH('dbo.Alliance', 'ExchangeRate') IS NULL
    ALTER TABLE dbo.Alliance ADD ExchangeRate DECIMAL(18,6) NULL;
IF COL_LENGTH('dbo.Alliance', 'SettlementPeriod') IS NULL
    ALTER TABLE dbo.Alliance ADD SettlementPeriod NVARCHAR(20) NOT NULL CONSTRAINT DF_Alliance_SettlementPeriod DEFAULT 'MONTHLY';
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Alliance_CreditLimit')
    ALTER TABLE dbo.Alliance ADD CONSTRAINT CK_Alliance_CreditLimit CHECK (CreditLimit IS NULL OR CreditLimit >= 0);
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Alliance_CurrencyMode')
    ALTER TABLE dbo.Alliance ADD CONSTRAINT CK_Alliance_CurrencyMode CHECK (
        (CurrencyMode = 'FIXED' AND SecondaryCurrencyCode IS NULL AND ExchangeRate IS NULL)
        OR (CurrencyMode = 'EXCHANGE_RATE' AND LEN(SecondaryCurrencyCode) = 3 AND SecondaryCurrencyCode <> CurrencyCode AND ExchangeRate > 0));
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Alliance_SettlementPeriod')
    ALTER TABLE dbo.Alliance ADD CONSTRAINT CK_Alliance_SettlementPeriod CHECK (SettlementPeriod IN ('WEEKLY','BIWEEKLY','MONTHLY'));
GO

-- 8.2 AllianceTourCommission: comisión distinta para un tour dentro de una alianza
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AllianceTourCommission' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.AllianceTourCommission (
        AllianceTourCommissionId UNIQUEIDENTIFIER NOT NULL,
        AllianceId               UNIQUEIDENTIFIER NOT NULL,
        TourId                   UNIQUEIDENTIFIER NOT NULL,
        CommissionType           NVARCHAR(20)     NOT NULL,
        CommissionValue          DECIMAL(18,2)    NOT NULL,
        CreatedAt                DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy                UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt                DATETIME2        NULL,
        UpdatedBy                UNIQUEIDENTIFIER NULL,
        DeletedAt                DATETIME2        NULL,
        DeletedBy                UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_AllianceTourCommission PRIMARY KEY (AllianceTourCommissionId),
        CONSTRAINT FK_ATC_Alliance FOREIGN KEY (AllianceId)
            REFERENCES dbo.Alliance (AllianceId) ON DELETE NO ACTION,
        CONSTRAINT FK_ATC_Tour FOREIGN KEY (TourId)
            REFERENCES dbo.Tour (TourId) ON DELETE NO ACTION,
        CONSTRAINT CK_ATC_CommissionType CHECK (CommissionType IN ('PERCENTAGE','FIXED')),
        CONSTRAINT CK_ATC_CommissionValue CHECK (CommissionValue >= 0)
    );
    CREATE UNIQUE INDEX UX_ATC_Alliance_Tour ON dbo.AllianceTourCommission (AllianceId, TourId) WHERE DeletedAt IS NULL;
    CREATE INDEX IX_ATC_TourId ON dbo.AllianceTourCommission (TourId);
END
GO

-- 8.3 Tour: porcentaje que se cobra si el cliente no se presenta
IF COL_LENGTH('dbo.Tour', 'NoShowPenaltyPercent') IS NULL
    ALTER TABLE dbo.Tour ADD NoShowPenaltyPercent DECIMAL(5,2) NOT NULL CONSTRAINT DF_Tour_NoShowPenaltyPercent DEFAULT 100;
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Tour_NoShowPenalty')
    ALTER TABLE dbo.Tour ADD CONSTRAINT CK_Tour_NoShowPenalty CHECK (NoShowPenaltyPercent BETWEEN 0 AND 100);
GO

-- 8.4 TourCancellationRule: política de cancelación del tour.
-- Si se cancela con MinHoursBefore horas o más de anticipación, se cobra PenaltyPercent del total.
-- Se usa la regla con el mayor MinHoursBefore que se cumpla. Sin reglas, cancelar no tiene cargo.
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'TourCancellationRule' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.TourCancellationRule (
        TourCancellationRuleId UNIQUEIDENTIFIER NOT NULL,
        TourId                 UNIQUEIDENTIFIER NOT NULL,
        MinHoursBefore         INT              NOT NULL,
        PenaltyPercent         DECIMAL(5,2)     NOT NULL,
        CreatedAt              DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy              UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt              DATETIME2        NULL,
        UpdatedBy              UNIQUEIDENTIFIER NULL,
        DeletedAt              DATETIME2        NULL,
        DeletedBy              UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_TourCancellationRule PRIMARY KEY (TourCancellationRuleId),
        CONSTRAINT FK_TCR_Tour FOREIGN KEY (TourId)
            REFERENCES dbo.Tour (TourId) ON DELETE NO ACTION,
        CONSTRAINT CK_TCR_Hours CHECK (MinHoursBefore >= 0),
        CONSTRAINT CK_TCR_Penalty CHECK (PenaltyPercent BETWEEN 0 AND 100)
    );
    CREATE UNIQUE INDEX UX_TCR_Tour_Hours ON dbo.TourCancellationRule (TourId, MinHoursBefore) WHERE DeletedAt IS NULL;
END
GO

-- 8.5 Settlement: liquidación entre la operadora y la reservante de una alianza, en una moneda.
-- La propone una empresa (PROPOSED), la otra la acepta (ACCEPTED = conciliada), y quien recibe el dinero
-- la marca como pagada (PAID). Cualquiera de las dos la puede rechazar antes de pagarse (REJECTED).
-- NetAmount > 0: la reservante le paga a la operadora. NetAmount < 0: la operadora le paga a la reservante.
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Settlement' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.Settlement (
        SettlementId          UNIQUEIDENTIFIER NOT NULL,
        AllianceId            UNIQUEIDENTIFIER NOT NULL,
        CurrencyCode          NVARCHAR(3)      NOT NULL,
        PeriodFrom            DATE             NOT NULL,
        PeriodTo              DATE             NOT NULL,
        Status                NVARCHAR(20)     NOT NULL,
        ReservationCount      INT              NOT NULL,
        TotalCharged          DECIMAL(18,2)    NOT NULL,
        TotalCommission       DECIMAL(18,2)    NOT NULL,
        OperatorOwes          DECIMAL(18,2)    NOT NULL,
        ReservantOwes         DECIMAL(18,2)    NOT NULL,
        NetAmount             DECIMAL(18,2)    NOT NULL,
        ProposedByCompanyId   UNIQUEIDENTIFIER NOT NULL,
        AcceptedAt            DATETIME2        NULL,
        AcceptedBy            UNIQUEIDENTIFIER NULL,
        PaidAt                DATETIME2        NULL,
        PaidBy                UNIQUEIDENTIFIER NULL,
        PaymentReference      NVARCHAR(200)    NULL,
        RejectedAt            DATETIME2        NULL,
        RejectedBy            UNIQUEIDENTIFIER NULL,
        RejectionReason       NVARCHAR(500)    NULL,
        Notes                 NVARCHAR(1000)   NULL,
        CreatedAt             DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy             UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt             DATETIME2        NULL,
        UpdatedBy             UNIQUEIDENTIFIER NULL,
        DeletedAt             DATETIME2        NULL,
        DeletedBy             UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_Settlement PRIMARY KEY (SettlementId),
        CONSTRAINT FK_Settlement_Alliance FOREIGN KEY (AllianceId)
            REFERENCES dbo.Alliance (AllianceId) ON DELETE NO ACTION,
        CONSTRAINT FK_Settlement_ProposedBy FOREIGN KEY (ProposedByCompanyId)
            REFERENCES dbo.Company (CompanyId) ON DELETE NO ACTION,
        CONSTRAINT CK_Settlement_Status CHECK (Status IN ('PROPOSED','ACCEPTED','PAID','REJECTED')),
        CONSTRAINT CK_Settlement_Period CHECK (PeriodFrom <= PeriodTo),
        CONSTRAINT CK_Settlement_Currency CHECK (LEN(CurrencyCode) = 3),
        CONSTRAINT CK_Settlement_Count CHECK (ReservationCount >= 0)
    );
    CREATE INDEX IX_Settlement_Alliance_Status ON dbo.Settlement (AllianceId, Status);
    CREATE INDEX IX_Settlement_PeriodTo ON dbo.Settlement (PeriodTo);
END
GO

-- 8.6 Reservation: modalidad de pago, política copiada al reservar, monto final y liquidación
-- PaymentMode:
--   FULL_AT_TOUR        el cliente paga todo a la operadora el día del tour; la operadora le debe la comisión a la reservante.
--   COMMISSION_PREPAID  la reservante ya cobró su comisión al cliente; la operadora cobra solo el balance.
--   CREDIT              el cliente paga todo a la reservante; la reservante le debe a la operadora el total menos la comisión.
IF COL_LENGTH('dbo.Reservation', 'PaymentMode') IS NULL
    ALTER TABLE dbo.Reservation ADD PaymentMode NVARCHAR(20) NOT NULL CONSTRAINT DF_Reservation_PaymentMode DEFAULT 'FULL_AT_TOUR';
IF COL_LENGTH('dbo.Reservation', 'CancellationPolicySnapshot') IS NULL
    ALTER TABLE dbo.Reservation ADD CancellationPolicySnapshot NVARCHAR(1000) NULL;
IF COL_LENGTH('dbo.Reservation', 'PenaltyPercent') IS NULL
    ALTER TABLE dbo.Reservation ADD PenaltyPercent DECIMAL(5,2) NULL;
IF COL_LENGTH('dbo.Reservation', 'ChargedAmount') IS NULL
    ALTER TABLE dbo.Reservation ADD ChargedAmount DECIMAL(18,2) NULL;
IF COL_LENGTH('dbo.Reservation', 'ChargeAdjustmentReason') IS NULL
    ALTER TABLE dbo.Reservation ADD ChargeAdjustmentReason NVARCHAR(500) NULL;
-- CommissionOverride: comisión final fijada a mano por un administrador (por ejemplo, sin comisión en una cancelación).
-- Null = comisión proporcional al monto cobrado.
IF COL_LENGTH('dbo.Reservation', 'CommissionOverride') IS NULL
    ALTER TABLE dbo.Reservation ADD CommissionOverride DECIMAL(18,2) NULL;
-- Moneda de liquidación (la de la alianza al reservar) y tipo de cambio copiado al reservar:
-- unidades de SettlementCurrencyCode por 1 unidad de CurrencyCode. Null en reservas anteriores (= su propia moneda, 1:1).
IF COL_LENGTH('dbo.Reservation', 'SettlementCurrencyCode') IS NULL
    ALTER TABLE dbo.Reservation ADD SettlementCurrencyCode NVARCHAR(3) NULL;
IF COL_LENGTH('dbo.Reservation', 'ExchangeRateSnapshot') IS NULL
    ALTER TABLE dbo.Reservation ADD ExchangeRateSnapshot DECIMAL(18,6) NULL;
IF COL_LENGTH('dbo.Reservation', 'SettlementId') IS NULL
    ALTER TABLE dbo.Reservation ADD SettlementId UNIQUEIDENTIFIER NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Reservation_PaymentMode')
    ALTER TABLE dbo.Reservation ADD CONSTRAINT CK_Reservation_PaymentMode CHECK (PaymentMode IN ('FULL_AT_TOUR','COMMISSION_PREPAID','CREDIT'));
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Reservation_PenaltyPercent')
    ALTER TABLE dbo.Reservation ADD CONSTRAINT CK_Reservation_PenaltyPercent CHECK (PenaltyPercent IS NULL OR PenaltyPercent BETWEEN 0 AND 100);
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Reservation_ChargedAmount')
    ALTER TABLE dbo.Reservation ADD CONSTRAINT CK_Reservation_ChargedAmount CHECK (ChargedAmount IS NULL OR ChargedAmount >= 0);
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Reservation_CommissionOverride')
    ALTER TABLE dbo.Reservation ADD CONSTRAINT CK_Reservation_CommissionOverride CHECK (CommissionOverride IS NULL OR CommissionOverride >= 0);
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Reservation_ExchangeRate')
    ALTER TABLE dbo.Reservation ADD CONSTRAINT CK_Reservation_ExchangeRate CHECK (ExchangeRateSnapshot IS NULL OR ExchangeRateSnapshot > 0);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Reservation_Settlement')
    ALTER TABLE dbo.Reservation ADD CONSTRAINT FK_Reservation_Settlement FOREIGN KEY (SettlementId)
        REFERENCES dbo.Settlement (SettlementId) ON DELETE NO ACTION;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Reservation_SettlementId')
    CREATE INDEX IX_Reservation_SettlementId ON dbo.Reservation (SettlementId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Reservation_Alliance_PaymentMode')
    CREATE INDEX IX_Reservation_Alliance_PaymentMode ON dbo.Reservation (AllianceId, PaymentMode);
GO
