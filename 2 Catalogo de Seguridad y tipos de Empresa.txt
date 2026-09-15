-- ============================================================
-- BLOQUE 2: CATÁLOGOS DE SEGURIDAD Y TIPOS
-- ============================================================

-- 2.1 CompanyType
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'CompanyType' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.CompanyType (
        CompanyTypeId   UNIQUEIDENTIFIER NOT NULL,
        Code            NVARCHAR(50)     NOT NULL,
        Name            NVARCHAR(100)    NOT NULL,
        Description     NVARCHAR(255)    NULL,
        DisplayOrder    INT              NOT NULL DEFAULT 0,
        IsActive        BIT              NOT NULL DEFAULT 1,
        CreatedAt       DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy       UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt       DATETIME2        NULL,
        UpdatedBy       UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_CompanyType PRIMARY KEY (CompanyTypeId),
        CONSTRAINT UX_CompanyType_Code UNIQUE (Code)
    );
    CREATE INDEX IX_CompanyType_IsActive_DisplayOrder
        ON dbo.CompanyType (IsActive, DisplayOrder);
END
GO

-- 2.2 Role
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Role' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.[Role] (
        RoleId          UNIQUEIDENTIFIER NOT NULL,
        Code            NVARCHAR(50)     NOT NULL,
        Name            NVARCHAR(100)    NOT NULL,
        Description     NVARCHAR(255)    NULL,
        DisplayOrder    INT              NOT NULL DEFAULT 0,
        IsSystem        BIT              NOT NULL DEFAULT 1,
        IsActive        BIT              NOT NULL DEFAULT 1,
        CreatedAt       DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy       UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt       DATETIME2        NULL,
        UpdatedBy       UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_Role PRIMARY KEY (RoleId),
        CONSTRAINT UX_Role_Code UNIQUE (Code)
    );
    CREATE INDEX IX_Role_IsActive_DisplayOrder
        ON dbo.[Role] (IsActive, DisplayOrder);
    CREATE INDEX IX_Role_IsSystem
        ON dbo.[Role] (IsSystem);
END
GO

-- 2.3 Permission
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Permission' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.Permission (
        PermissionId    UNIQUEIDENTIFIER  NOT NULL,
        Code            NVARCHAR(100)     NOT NULL,
        Module          NVARCHAR(50)      NOT NULL,
        [Action]        NVARCHAR(50)      NOT NULL,
        Name            NVARCHAR(150)     NOT NULL,
        Description     NVARCHAR(255)     NULL,
        DisplayOrder    INT               NOT NULL DEFAULT 0,
        IsSystem        BIT               NOT NULL DEFAULT 1,
        IsActive        BIT               NOT NULL DEFAULT 1,
        CreatedAt       DATETIME2         NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy       UNIQUEIDENTIFIER  NOT NULL,
        UpdatedAt       DATETIME2         NULL,
        UpdatedBy       UNIQUEIDENTIFIER  NULL,
        CONSTRAINT PK_Permission PRIMARY KEY (PermissionId),
        CONSTRAINT UX_Permission_Code UNIQUE (Code),
        CONSTRAINT CK_Permission_CodeFormat CHECK (Code LIKE '%.%')
    );
    CREATE INDEX IX_Permission_Module ON dbo.Permission (Module);
    CREATE INDEX IX_Permission_Module_Action ON dbo.Permission (Module, [Action]);
    CREATE INDEX IX_Permission_IsActive_DisplayOrder ON dbo.Permission (IsActive, DisplayOrder);
END
GO