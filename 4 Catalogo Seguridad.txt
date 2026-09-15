-- ============================================================
-- BLOQUE 4: SEGURIDAD
-- ============================================================

-- 4.1 User
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'User' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.[User] (
        UserId              UNIQUEIDENTIFIER NOT NULL,
        CompanyId           UNIQUEIDENTIFIER NULL,  -- NULL = Super Admin
        BranchId            UNIQUEIDENTIFIER NULL,
        RoleId              UNIQUEIDENTIFIER NOT NULL,
        UserStatusId        UNIQUEIDENTIFIER NOT NULL,
        FirstName           NVARCHAR(100)    NOT NULL,
        LastName            NVARCHAR(100)    NOT NULL,
        Email               NVARCHAR(255)    NOT NULL,
        Phone               NVARCHAR(50)     NULL,
        PasswordHash        NVARCHAR(500)    NOT NULL,
        FailedLoginAttempts INT              NOT NULL DEFAULT 0,
        LockedUntil         DATETIME2        NULL,
        LastLoginAt         DATETIME2        NULL,
        PasswordChangedAt   DATETIME2        NULL,
        CreatedAt           DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy           UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt           DATETIME2        NULL,
        UpdatedBy           UNIQUEIDENTIFIER NULL,
        DeletedAt           DATETIME2        NULL,
        DeletedBy           UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_User PRIMARY KEY (UserId),
        CONSTRAINT FK_User_Company FOREIGN KEY (CompanyId)
            REFERENCES dbo.Company (CompanyId) ON DELETE NO ACTION,
        CONSTRAINT FK_User_Branch FOREIGN KEY (BranchId)
            REFERENCES dbo.Branch (BranchId) ON DELETE NO ACTION,
        CONSTRAINT FK_User_Role FOREIGN KEY (RoleId)
            REFERENCES dbo.[Role] (RoleId) ON DELETE NO ACTION,
        CONSTRAINT FK_User_Status FOREIGN KEY (UserStatusId)
            REFERENCES dbo.UserStatus (UserStatusId) ON DELETE NO ACTION,
        CONSTRAINT UX_User_Email UNIQUE (Email),
        CONSTRAINT CK_User_FailedLogin CHECK (FailedLoginAttempts >= 0)
    );
    CREATE INDEX IX_User_CompanyId ON dbo.[User] (CompanyId);
    CREATE INDEX IX_User_BranchId ON dbo.[User] (BranchId);
    CREATE INDEX IX_User_RoleId ON dbo.[User] (RoleId);
    CREATE INDEX IX_User_UserStatusId ON dbo.[User] (UserStatusId);
    CREATE INDEX IX_User_CompanyId_RoleId ON dbo.[User] (CompanyId, RoleId);
    CREATE INDEX IX_User_CompanyId_Status ON dbo.[User] (CompanyId, UserStatusId);
    CREATE INDEX IX_User_LastName ON dbo.[User] (LastName);
END
GO

-- 4.2 RolePermission (tabla puente N:M)
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'RolePermission' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.RolePermission (
        RoleId       UNIQUEIDENTIFIER NOT NULL,
        PermissionId UNIQUEIDENTIFIER NOT NULL,
        CONSTRAINT PK_RolePermission PRIMARY KEY (RoleId, PermissionId),
        CONSTRAINT FK_RolePermission_Role FOREIGN KEY (RoleId)
            REFERENCES dbo.[Role] (RoleId) ON DELETE CASCADE,
        CONSTRAINT FK_RolePermission_Permission FOREIGN KEY (PermissionId)
            REFERENCES dbo.Permission (PermissionId) ON DELETE CASCADE
    );
    CREATE INDEX IX_RolePermission_PermissionId ON dbo.RolePermission (PermissionId);
END
GO

-- 4.3 UserPermission
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'UserPermission' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.UserPermission (
        UserPermissionId UNIQUEIDENTIFIER  NOT NULL,
        UserId           UNIQUEIDENTIFIER  NOT NULL,
        PermissionId     UNIQUEIDENTIFIER  NOT NULL,
        IsGranted        BIT               NOT NULL DEFAULT 1,
        ExpiresAt        DATETIME2         NULL,
        Reason           NVARCHAR(500)     NULL,
        GrantedBy        UNIQUEIDENTIFIER  NOT NULL,
        GrantedAt        DATETIME2         NOT NULL DEFAULT SYSUTCDATETIME(),
        RevokedAt        DATETIME2         NULL,
        RevokedBy        UNIQUEIDENTIFIER  NULL,
        CreatedAt        DATETIME2         NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy        UNIQUEIDENTIFIER  NOT NULL,
        UpdatedAt        DATETIME2         NULL,
        UpdatedBy        UNIQUEIDENTIFIER  NULL,
        DeletedAt        DATETIME2         NULL,
        DeletedBy        UNIQUEIDENTIFIER  NULL,
        CONSTRAINT PK_UserPermission PRIMARY KEY (UserPermissionId),
        CONSTRAINT FK_UserPermission_User FOREIGN KEY (UserId)
            REFERENCES dbo.[User] (UserId) ON DELETE NO ACTION,
        CONSTRAINT FK_UserPermission_Permission FOREIGN KEY (PermissionId)
            REFERENCES dbo.Permission (PermissionId) ON DELETE NO ACTION,
        CONSTRAINT UX_UserPermission_UserId_PermissionId UNIQUE (UserId, PermissionId)
    );
    CREATE INDEX IX_UserPermission_UserId ON dbo.UserPermission (UserId);
    CREATE INDEX IX_UserPermission_PermissionId ON dbo.UserPermission (PermissionId);
    CREATE INDEX IX_UserPermission_UserId_IsGranted ON dbo.UserPermission (UserId, IsGranted);
    CREATE INDEX IX_UserPermission_ExpiresAt ON dbo.UserPermission (ExpiresAt)
        WHERE ExpiresAt IS NOT NULL;
END
GO