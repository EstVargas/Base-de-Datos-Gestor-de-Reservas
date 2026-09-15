-- ============================================================
-- BLOQUE 1: CATÁLOGOS DE ESTADO (Master Data)
-- ============================================================

-- 1.1 CompanyStatus
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'CompanyStatus' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.CompanyStatus (
        CompanyStatusId   UNIQUEIDENTIFIER NOT NULL,
        Code              NVARCHAR(50)     NOT NULL,
        Name              NVARCHAR(100)    NOT NULL,
        Description       NVARCHAR(255)    NULL,
        DisplayOrder      INT              NOT NULL DEFAULT 0,
        IsActive          BIT              NOT NULL DEFAULT 1,
        CreatedAt         DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy         UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt         DATETIME2        NULL,
        UpdatedBy         UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_CompanyStatus PRIMARY KEY (CompanyStatusId),
        CONSTRAINT UX_CompanyStatus_Code UNIQUE (Code)
    );
    CREATE INDEX IX_CompanyStatus_IsActive_DisplayOrder
        ON dbo.CompanyStatus (IsActive, DisplayOrder);
END
GO

-- 1.2 BranchStatus
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'BranchStatus' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.BranchStatus (
        BranchStatusId    UNIQUEIDENTIFIER NOT NULL,
        Code              NVARCHAR(50)     NOT NULL,
        Name              NVARCHAR(100)    NOT NULL,
        Description       NVARCHAR(255)    NULL,
        DisplayOrder      INT              NOT NULL DEFAULT 0,
        IsActive          BIT              NOT NULL DEFAULT 1,
        CreatedAt         DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy         UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt         DATETIME2        NULL,
        UpdatedBy         UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_BranchStatus PRIMARY KEY (BranchStatusId),
        CONSTRAINT UX_BranchStatus_Code UNIQUE (Code)
    );
    CREATE INDEX IX_BranchStatus_IsActive_DisplayOrder
        ON dbo.BranchStatus (IsActive, DisplayOrder);
END
GO

-- 1.3 UserStatus
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'UserStatus' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.UserStatus (
        UserStatusId      UNIQUEIDENTIFIER NOT NULL,
        Code              NVARCHAR(50)     NOT NULL,
        Name              NVARCHAR(100)    NOT NULL,
        Description       NVARCHAR(255)    NULL,
        DisplayOrder      INT              NOT NULL DEFAULT 0,
        IsActive          BIT              NOT NULL DEFAULT 1,
        CreatedAt         DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy         UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt         DATETIME2        NULL,
        UpdatedBy         UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_UserStatus PRIMARY KEY (UserStatusId),
        CONSTRAINT UX_UserStatus_Code UNIQUE (Code)
    );
    CREATE INDEX IX_UserStatus_IsActive_DisplayOrder
        ON dbo.UserStatus (IsActive, DisplayOrder);
END
GO

-- 1.4 TourStatus
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'TourStatus' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.TourStatus (
        TourStatusId      UNIQUEIDENTIFIER NOT NULL,
        Code              NVARCHAR(50)     NOT NULL,
        Name              NVARCHAR(100)    NOT NULL,
        Description       NVARCHAR(255)    NULL,
        DisplayOrder      INT              NOT NULL DEFAULT 0,
        IsActive          BIT              NOT NULL DEFAULT 1,
        CreatedAt         DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy         UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt         DATETIME2        NULL,
        UpdatedBy         UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_TourStatus PRIMARY KEY (TourStatusId),
        CONSTRAINT UX_TourStatus_Code UNIQUE (Code)
    );
    CREATE INDEX IX_TourStatus_IsActive_DisplayOrder
        ON dbo.TourStatus (IsActive, DisplayOrder);
END
GO

-- 1.5 ScheduleStatus
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ScheduleStatus' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.ScheduleStatus (
        ScheduleStatusId  UNIQUEIDENTIFIER NOT NULL,
        Code              NVARCHAR(50)     NOT NULL,
        Name              NVARCHAR(100)    NOT NULL,
        Description       NVARCHAR(255)    NULL,
        DisplayOrder      INT              NOT NULL DEFAULT 0,
        IsActive          BIT              NOT NULL DEFAULT 1,
        CreatedAt         DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy         UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt         DATETIME2        NULL,
        UpdatedBy         UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_ScheduleStatus PRIMARY KEY (ScheduleStatusId),
        CONSTRAINT UX_ScheduleStatus_Code UNIQUE (Code)
    );
    CREATE INDEX IX_ScheduleStatus_IsActive_DisplayOrder
        ON dbo.ScheduleStatus (IsActive, DisplayOrder);
END
GO

-- 1.6 ReservationStatus
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ReservationStatus' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.ReservationStatus (
        ReservationStatusId UNIQUEIDENTIFIER NOT NULL,
        Code                NVARCHAR(50)     NOT NULL,
        Name                NVARCHAR(100)    NOT NULL,
        Description         NVARCHAR(255)    NULL,
        DisplayOrder        INT              NOT NULL DEFAULT 0,
        IsActive            BIT              NOT NULL DEFAULT 1,
        CreatedAt           DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy           UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt           DATETIME2        NULL,
        UpdatedBy           UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_ReservationStatus PRIMARY KEY (ReservationStatusId),
        CONSTRAINT UX_ReservationStatus_Code UNIQUE (Code)
    );
    CREATE INDEX IX_ReservationStatus_IsActive_DisplayOrder
        ON dbo.ReservationStatus (IsActive, DisplayOrder);
END
GO

-- 1.7 AllianceStatus
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AllianceStatus' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.AllianceStatus (
        AllianceStatusId  UNIQUEIDENTIFIER NOT NULL,
        Code              NVARCHAR(50)     NOT NULL,
        Name              NVARCHAR(100)    NOT NULL,
        Description       NVARCHAR(255)    NULL,
        DisplayOrder      INT              NOT NULL DEFAULT 0,
        IsActive          BIT              NOT NULL DEFAULT 1,
        CreatedAt         DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy         UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt         DATETIME2        NULL,
        UpdatedBy         UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_AllianceStatus PRIMARY KEY (AllianceStatusId),
        CONSTRAINT UX_AllianceStatus_Code UNIQUE (Code)
    );
    CREATE INDEX IX_AllianceStatus_IsActive_DisplayOrder
        ON dbo.AllianceStatus (IsActive, DisplayOrder);
END
GO