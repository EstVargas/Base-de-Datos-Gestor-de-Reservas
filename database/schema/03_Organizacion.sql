-- ============================================================
-- BLOQUE 3: ORGANIZACIÓN
-- ============================================================

-- 3.1 Company
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Company' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.Company (
        CompanyId         UNIQUEIDENTIFIER NOT NULL,
        CompanyTypeId     UNIQUEIDENTIFIER NOT NULL,
        CompanyStatusId   UNIQUEIDENTIFIER NOT NULL,
        Code              NVARCHAR(100)    NOT NULL,
        LegalName         NVARCHAR(255)    NOT NULL,
        CommercialName    NVARCHAR(255)    NOT NULL,
        TaxIdentification NVARCHAR(50)     NULL,
        Email             NVARCHAR(255)    NULL,
        Phone             NVARCHAR(50)     NULL,
        Address           NVARCHAR(500)    NULL,
        CountryCode       NVARCHAR(2)      NOT NULL,
        CurrencyCode      NVARCHAR(3)      NOT NULL,
        TimeZoneId        NVARCHAR(50)     NOT NULL,
        CreatedAt         DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy         UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt         DATETIME2        NULL,
        UpdatedBy         UNIQUEIDENTIFIER NULL,
        DeletedAt         DATETIME2        NULL,
        DeletedBy         UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_Company PRIMARY KEY (CompanyId),
        CONSTRAINT FK_Company_CompanyType FOREIGN KEY (CompanyTypeId)
            REFERENCES dbo.CompanyType (CompanyTypeId) ON DELETE NO ACTION,
        CONSTRAINT FK_Company_CompanyStatus FOREIGN KEY (CompanyStatusId)
            REFERENCES dbo.CompanyStatus (CompanyStatusId) ON DELETE NO ACTION,
        CONSTRAINT UX_Company_Code UNIQUE (Code),
        CONSTRAINT CK_Company_CountryCode CHECK (LEN(CountryCode) = 2),
        CONSTRAINT CK_Company_CurrencyCode CHECK (LEN(CurrencyCode) = 3)
    );
    CREATE INDEX IX_Company_CompanyTypeId ON dbo.Company (CompanyTypeId);
    CREATE INDEX IX_Company_CompanyStatusId ON dbo.Company (CompanyStatusId);
    CREATE INDEX IX_Company_LegalName ON dbo.Company (LegalName);
    CREATE INDEX IX_Company_CommercialName ON dbo.Company (CommercialName);
    CREATE INDEX IX_Company_CountryCode ON dbo.Company (CountryCode);
    CREATE INDEX IX_Company_TaxIdentification
        ON dbo.Company (TaxIdentification)
        WHERE TaxIdentification IS NOT NULL;
END
GO

-- 3.2 Branch
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Branch' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.Branch (
        BranchId        UNIQUEIDENTIFIER NOT NULL,
        CompanyId       UNIQUEIDENTIFIER NOT NULL,
        BranchStatusId  UNIQUEIDENTIFIER NOT NULL,
        Code            NVARCHAR(100)    NOT NULL,
        Name            NVARCHAR(100)    NOT NULL,
        Email           NVARCHAR(255)    NULL,
        Phone           NVARCHAR(50)     NULL,
        Address         NVARCHAR(500)    NULL,
        CountryCode     NVARCHAR(2)      NOT NULL,
        TimeZoneId      NVARCHAR(50)     NOT NULL,
        CreatedAt       DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy       UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt       DATETIME2        NULL,
        UpdatedBy       UNIQUEIDENTIFIER NULL,
        DeletedAt       DATETIME2        NULL,
        DeletedBy       UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_Branch PRIMARY KEY (BranchId),
        CONSTRAINT FK_Branch_Company FOREIGN KEY (CompanyId)
            REFERENCES dbo.Company (CompanyId) ON DELETE NO ACTION,
        CONSTRAINT FK_Branch_BranchStatus FOREIGN KEY (BranchStatusId)
            REFERENCES dbo.BranchStatus (BranchStatusId) ON DELETE NO ACTION,
        CONSTRAINT UX_Branch_CompanyId_Code UNIQUE (CompanyId, Code),
        CONSTRAINT CK_Branch_CountryCode CHECK (LEN(CountryCode) = 2)
    );
    CREATE INDEX IX_Branch_CompanyId ON dbo.Branch (CompanyId);
    CREATE INDEX IX_Branch_BranchStatusId ON dbo.Branch (BranchStatusId);
    CREATE INDEX IX_Branch_CompanyId_Status ON dbo.Branch (CompanyId, BranchStatusId);
    CREATE INDEX IX_Branch_Name ON dbo.Branch (Name);
    CREATE INDEX IX_Branch_CountryCode ON dbo.Branch (CountryCode);
END
GO

-- 3.3 Alliance
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Alliance' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.Alliance (
        AllianceId           UNIQUEIDENTIFIER NOT NULL,
        OperatorCompanyId    UNIQUEIDENTIFIER NOT NULL,
        ReservantCompanyId   UNIQUEIDENTIFIER NOT NULL,
        AllianceStatusId     UNIQUEIDENTIFIER NOT NULL,
        CommissionType       NVARCHAR(20)     NOT NULL,
        CommissionValue      DECIMAL(18,2)    NOT NULL,
        CurrencyCode         NVARCHAR(3)      NOT NULL,
        StartDate            DATE             NOT NULL,
        EndDate              DATE             NOT NULL,
        Notes                NVARCHAR(1000)   NULL,
        CreatedAt            DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy            UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt            DATETIME2        NULL,
        UpdatedBy            UNIQUEIDENTIFIER NULL,
        DeletedAt            DATETIME2        NULL,
        DeletedBy            UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_Alliance PRIMARY KEY (AllianceId),
        CONSTRAINT FK_Alliance_Operator FOREIGN KEY (OperatorCompanyId)
            REFERENCES dbo.Company (CompanyId) ON DELETE NO ACTION,
        CONSTRAINT FK_Alliance_Reservant FOREIGN KEY (ReservantCompanyId)
            REFERENCES dbo.Company (CompanyId) ON DELETE NO ACTION,
        CONSTRAINT FK_Alliance_Status FOREIGN KEY (AllianceStatusId)
            REFERENCES dbo.AllianceStatus (AllianceStatusId) ON DELETE NO ACTION,
        CONSTRAINT CK_Alliance_SelfReference CHECK (OperatorCompanyId <> ReservantCompanyId),
        CONSTRAINT CK_Alliance_Dates CHECK (StartDate <= EndDate),
        CONSTRAINT CK_Alliance_CommissionType CHECK (CommissionType IN ('PERCENTAGE','FIXED')),
        CONSTRAINT CK_Alliance_CommissionValue CHECK (CommissionValue >= 0),
        CONSTRAINT CK_Alliance_CurrencyCode CHECK (LEN(CurrencyCode) = 3)
    );
    CREATE INDEX IX_Alliance_OperatorCompanyId ON dbo.Alliance (OperatorCompanyId);
    CREATE INDEX IX_Alliance_ReservantCompanyId ON dbo.Alliance (ReservantCompanyId);
    CREATE INDEX IX_Alliance_AllianceStatusId ON dbo.Alliance (AllianceStatusId);
    CREATE INDEX IX_Alliance_StartDate_EndDate ON dbo.Alliance (StartDate, EndDate);
    CREATE INDEX IX_Alliance_Operator_Status ON dbo.Alliance (OperatorCompanyId, AllianceStatusId);
    CREATE INDEX IX_Alliance_Reservant_Status ON dbo.Alliance (ReservantCompanyId, AllianceStatusId);
END
GO