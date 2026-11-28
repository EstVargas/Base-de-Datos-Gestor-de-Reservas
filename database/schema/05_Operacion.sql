-- ============================================================
-- BLOQUE 5: OPERACIÓN
-- ============================================================

-- 5.1 Tour
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Tour' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.Tour (
        TourId              UNIQUEIDENTIFIER NOT NULL,
        OperatorCompanyId   UNIQUEIDENTIFIER NOT NULL,
        TourStatusId        UNIQUEIDENTIFIER NOT NULL,
        Code                NVARCHAR(100)    NOT NULL,
        Name                NVARCHAR(100)    NOT NULL,
        Description         NVARCHAR(MAX)    NULL,
        DurationMinutes     INT              NOT NULL,
        Restrictions        NVARCHAR(1000)   NULL,
        Recommendations     NVARCHAR(1000)   NULL,
        CreatedAt           DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy           UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt           DATETIME2        NULL,
        UpdatedBy           UNIQUEIDENTIFIER NULL,
        DeletedAt           DATETIME2        NULL,
        DeletedBy           UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_Tour PRIMARY KEY (TourId),
        CONSTRAINT FK_Tour_Operator FOREIGN KEY (OperatorCompanyId)
            REFERENCES dbo.Company (CompanyId) ON DELETE NO ACTION,
        CONSTRAINT FK_Tour_Status FOREIGN KEY (TourStatusId)
            REFERENCES dbo.TourStatus (TourStatusId) ON DELETE NO ACTION,
        CONSTRAINT UX_Tour_Operator_Code UNIQUE (OperatorCompanyId, Code),
        CONSTRAINT CK_Tour_Duration CHECK (DurationMinutes > 0)
    );
    CREATE INDEX IX_Tour_OperatorCompanyId ON dbo.Tour (OperatorCompanyId);
    CREATE INDEX IX_Tour_TourStatusId ON dbo.Tour (TourStatusId);
    CREATE INDEX IX_Tour_Name ON dbo.Tour (Name);
    CREATE INDEX IX_Tour_Operator_Status ON dbo.Tour (OperatorCompanyId, TourStatusId);
END
GO

-- 5.2 TourSchedule
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'TourSchedule' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.TourSchedule (
        TourScheduleId   UNIQUEIDENTIFIER NOT NULL,
        TourId           UNIQUEIDENTIFIER NOT NULL,
        ScheduleStatusId UNIQUEIDENTIFIER NOT NULL,
        StartTime        TIME             NOT NULL,
        Capacity         INT              NOT NULL,
        CurrencyCode     NVARCHAR(3)      NOT NULL,
        CurrentPrice     DECIMAL(18,2)    NOT NULL,
        CreatedAt        DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy        UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt        DATETIME2        NULL,
        UpdatedBy        UNIQUEIDENTIFIER NULL,
        DeletedAt        DATETIME2        NULL,
        DeletedBy        UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_TourSchedule PRIMARY KEY (TourScheduleId),
        CONSTRAINT FK_TourSchedule_Tour FOREIGN KEY (TourId)
            REFERENCES dbo.Tour (TourId) ON DELETE NO ACTION,
        CONSTRAINT FK_TourSchedule_Status FOREIGN KEY (ScheduleStatusId)
            REFERENCES dbo.ScheduleStatus (ScheduleStatusId) ON DELETE NO ACTION,
        CONSTRAINT CK_TourSchedule_Capacity CHECK (Capacity > 0),
        CONSTRAINT CK_TourSchedule_Price CHECK (CurrentPrice >= 0),
        CONSTRAINT CK_TourSchedule_Currency CHECK (LEN(CurrencyCode) = 3)
    );
    CREATE INDEX IX_TourSchedule_TourId ON dbo.TourSchedule (TourId);
    CREATE INDEX IX_TourSchedule_ScheduleStatusId ON dbo.TourSchedule (ScheduleStatusId);
    CREATE INDEX IX_TourSchedule_StartTime ON dbo.TourSchedule (StartTime);
    CREATE INDEX IX_TourSchedule_TourId_Status ON dbo.TourSchedule (TourId, ScheduleStatusId);
END
GO

-- 5.3 OperationCalendar (1:1 con TourSchedule)
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'OperationCalendar' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.OperationCalendar (
        OperationCalendarId UNIQUEIDENTIFIER NOT NULL,
        TourScheduleId      UNIQUEIDENTIFIER NOT NULL,
        Monday              BIT              NOT NULL DEFAULT 0,
        Tuesday             BIT              NOT NULL DEFAULT 0,
        Wednesday           BIT              NOT NULL DEFAULT 0,
        Thursday            BIT              NOT NULL DEFAULT 0,
        Friday              BIT              NOT NULL DEFAULT 0,
        Saturday            BIT              NOT NULL DEFAULT 0,
        Sunday              BIT              NOT NULL DEFAULT 0,
        CreatedAt           DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy           UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt           DATETIME2        NULL,
        UpdatedBy           UNIQUEIDENTIFIER NULL,
        DeletedAt           DATETIME2        NULL,
        DeletedBy           UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_OperationCalendar PRIMARY KEY (OperationCalendarId),
        CONSTRAINT FK_OperationCalendar_Schedule FOREIGN KEY (TourScheduleId)
            REFERENCES dbo.TourSchedule (TourScheduleId) ON DELETE NO ACTION,
        CONSTRAINT UX_OperationCalendar_TourScheduleId UNIQUE (TourScheduleId),
        CONSTRAINT CK_OperationCalendar_AtLeastOneDay CHECK (
            CAST(Monday AS INT) + CAST(Tuesday AS INT) + CAST(Wednesday AS INT) + CAST(Thursday AS INT)
            + CAST(Friday AS INT) + CAST(Saturday AS INT) + CAST(Sunday AS INT) >= 1
        )
    );
END
GO

-- 5.4 OperationCalendarException
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'OperationCalendarException' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.OperationCalendarException (
        OperationCalendarExceptionId UNIQUEIDENTIFIER NOT NULL,
        OperationCalendarId          UNIQUEIDENTIFIER NOT NULL,
        Date                         DATE             NOT NULL,
        Type                         NVARCHAR(20)     NOT NULL,
        Reason                       NVARCHAR(500)    NULL,
        CreatedAt                    DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy                    UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt                    DATETIME2        NULL,
        UpdatedBy                    UNIQUEIDENTIFIER NULL,
        DeletedAt                    DATETIME2        NULL,
        DeletedBy                    UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_OperationCalendarException PRIMARY KEY (OperationCalendarExceptionId),
        CONSTRAINT FK_OCE_Calendar FOREIGN KEY (OperationCalendarId)
            REFERENCES dbo.OperationCalendar (OperationCalendarId) ON DELETE NO ACTION,
        CONSTRAINT UX_OCE_Calendar_Date UNIQUE (OperationCalendarId, Date),
        CONSTRAINT CK_OCE_Type CHECK (Type IN ('BLOCKED','HOLIDAY','SUSPENDED'))
    );
    CREATE INDEX IX_OCE_Type ON dbo.OperationCalendarException (Type);
    CREATE INDEX IX_OCE_Date ON dbo.OperationCalendarException (Date);
    CREATE INDEX IX_OCE_Calendar_Date_Type
        ON dbo.OperationCalendarException (OperationCalendarId, Date, Type);
END
GO

-- 5.5 Reservation
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Reservation' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.Reservation (
        ReservationId             UNIQUEIDENTIFIER NOT NULL,
        AllianceId                UNIQUEIDENTIFIER NOT NULL,
        BranchId                  UNIQUEIDENTIFIER NOT NULL,
        TourScheduleId            UNIQUEIDENTIFIER NOT NULL,
        TourDate                  DATE             NOT NULL,
        TimeZoneId                NVARCHAR(50)     NOT NULL,
        ReservationStatusId       UNIQUEIDENTIFIER NOT NULL,
        NumberOfParticipants      INT              NOT NULL,
        PriceSnapshot             DECIMAL(18,2)    NOT NULL,
        CurrencyCode              NVARCHAR(3)      NOT NULL,
        CommissionTypeSnapshot    NVARCHAR(20)     NOT NULL,
        CommissionValueSnapshot   DECIMAL(18,2)    NOT NULL,
        CommissionAmountSnapshot  DECIMAL(18,2)    NOT NULL,
        CommissionCurrencyCode    NVARCHAR(3)      NOT NULL,
        ConfirmationDate          DATETIME2        NULL,
        CancellationDate          DATETIME2        NULL,
        CancellationReason        NVARCHAR(500)    NULL,
        CreatedAt                 DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy                 UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt                 DATETIME2        NULL,
        UpdatedBy                 UNIQUEIDENTIFIER NULL,
        DeletedAt                 DATETIME2        NULL,
        DeletedBy                 UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_Reservation PRIMARY KEY (ReservationId),
        CONSTRAINT FK_Reservation_Alliance FOREIGN KEY (AllianceId)
            REFERENCES dbo.Alliance (AllianceId) ON DELETE NO ACTION,
        CONSTRAINT FK_Reservation_Branch FOREIGN KEY (BranchId)
            REFERENCES dbo.Branch (BranchId) ON DELETE NO ACTION,
        CONSTRAINT FK_Reservation_Schedule FOREIGN KEY (TourScheduleId)
            REFERENCES dbo.TourSchedule (TourScheduleId) ON DELETE NO ACTION,
        CONSTRAINT FK_Reservation_Status FOREIGN KEY (ReservationStatusId)
            REFERENCES dbo.ReservationStatus (ReservationStatusId) ON DELETE NO ACTION,
        CONSTRAINT CK_Reservation_Participants CHECK (NumberOfParticipants > 0),
        CONSTRAINT CK_Reservation_Price CHECK (PriceSnapshot >= 0),
        CONSTRAINT CK_Reservation_CommissionType CHECK (CommissionTypeSnapshot IN ('PERCENTAGE','FIXED')),
        CONSTRAINT CK_Reservation_CommissionValue CHECK (CommissionValueSnapshot >= 0),
        CONSTRAINT CK_Reservation_CommissionAmount CHECK (CommissionAmountSnapshot >= 0),
        CONSTRAINT CK_Reservation_CurrencyCode CHECK (LEN(CurrencyCode) = 3),
        CONSTRAINT CK_Reservation_CommissionCurrency CHECK (LEN(CommissionCurrencyCode) = 3)
    );
    CREATE INDEX IX_Reservation_AllianceId ON dbo.Reservation (AllianceId);
    CREATE INDEX IX_Reservation_BranchId ON dbo.Reservation (BranchId);
    CREATE INDEX IX_Reservation_TourScheduleId ON dbo.Reservation (TourScheduleId);
    CREATE INDEX IX_Reservation_ReservationStatusId ON dbo.Reservation (ReservationStatusId);
    CREATE INDEX IX_Reservation_TourDate ON dbo.Reservation (TourDate);
    CREATE INDEX IX_Reservation_Schedule_Date ON dbo.Reservation (TourScheduleId, TourDate);
    CREATE INDEX IX_Reservation_Branch_Date ON dbo.Reservation (BranchId, TourDate);
    CREATE INDEX IX_Reservation_Alliance_Date ON dbo.Reservation (AllianceId, TourDate);
    CREATE INDEX IX_Reservation_CreatedAt ON dbo.Reservation (CreatedAt);
END
GO

-- 5.6 Participant
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Participant' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.Participant (
        ParticipantId UNIQUEIDENTIFIER NOT NULL,
        ReservationId UNIQUEIDENTIFIER NOT NULL,
        FirstName     NVARCHAR(100)    NOT NULL,
        LastName      NVARCHAR(100)    NOT NULL,
        Email         NVARCHAR(255)    NULL,
        Phone         NVARCHAR(50)     NULL,
        Notes         NVARCHAR(1000)   NULL,
        CreatedAt     DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy     UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt     DATETIME2        NULL,
        UpdatedBy     UNIQUEIDENTIFIER NULL,
        DeletedAt     DATETIME2        NULL,
        DeletedBy     UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_Participant PRIMARY KEY (ParticipantId),
        CONSTRAINT FK_Participant_Reservation FOREIGN KEY (ReservationId)
            REFERENCES dbo.Reservation (ReservationId) ON DELETE NO ACTION
    );
    CREATE INDEX IX_Participant_ReservationId ON dbo.Participant (ReservationId);
    CREATE INDEX IX_Participant_ReservationId_DeletedAt
        ON dbo.Participant (ReservationId, DeletedAt);
    CREATE INDEX IX_Participant_Email
        ON dbo.Participant (Email)
        WHERE Email IS NOT NULL;
    CREATE INDEX IX_Participant_LastName ON dbo.Participant (LastName);
END
GO