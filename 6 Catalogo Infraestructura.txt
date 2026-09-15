-- ============================================================
-- BLOQUE 6: INFRAESTRUCTURA
-- ============================================================

-- 6.1 NotificationTemplate
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'NotificationTemplate' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.NotificationTemplate (
        NotificationTemplateId UNIQUEIDENTIFIER  NOT NULL,
        Code                   NVARCHAR(100)     NOT NULL,
        Name                   NVARCHAR(150)     NOT NULL,
        Description            NVARCHAR(500)     NULL,
        EventType              NVARCHAR(50)      NOT NULL,
        Channel                NVARCHAR(20)      NOT NULL,
        Subject                NVARCHAR(255)     NULL,
        Body                   NVARCHAR(MAX)     NOT NULL,
        LanguageCode           NVARCHAR(5)       NOT NULL DEFAULT 'es',
        IsActive               BIT               NOT NULL DEFAULT 1,
        CreatedAt              DATETIME2         NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy              UNIQUEIDENTIFIER  NOT NULL,
        UpdatedAt              DATETIME2         NULL,
        UpdatedBy              UNIQUEIDENTIFIER  NULL,
        CONSTRAINT PK_NotificationTemplate PRIMARY KEY (NotificationTemplateId),
        CONSTRAINT UX_NotificationTemplate_Code UNIQUE (Code),
        CONSTRAINT CK_NT_Channel CHECK (Channel IN ('EMAIL','WHATSAPP'))
    );
    CREATE INDEX IX_NotificationTemplate_IsActive
        ON dbo.NotificationTemplate (IsActive);
    -- Índice único filtrado: una plantilla activa por evento+canal+idioma
    CREATE UNIQUE INDEX UX_NT_Event_Channel_Language_Active
        ON dbo.NotificationTemplate (EventType, Channel, LanguageCode)
        WHERE IsActive = 1;
END
GO

-- 6.2 Notification
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Notification' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.Notification (
        NotificationId          UNIQUEIDENTIFIER NOT NULL,
        ReservationId           UNIQUEIDENTIFIER NOT NULL,
        NotificationTemplateId  UNIQUEIDENTIFIER NOT NULL,
        Channel                 NVARCHAR(20)     NOT NULL,
        Recipient               NVARCHAR(255)    NOT NULL,
        Status                  NVARCHAR(20)     NOT NULL DEFAULT 'PENDING',
        SentAt                  DATETIME2        NULL,
        DeliveredAt             DATETIME2        NULL,
        ErrorMessage            NVARCHAR(1000)   NULL,
        CreatedAt               DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy               UNIQUEIDENTIFIER NULL,
        UpdatedAt               DATETIME2        NULL,
        UpdatedBy               UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_Notification PRIMARY KEY (NotificationId),
        CONSTRAINT FK_Notification_Reservation FOREIGN KEY (ReservationId)
            REFERENCES dbo.Reservation (ReservationId) ON DELETE NO ACTION,
        CONSTRAINT FK_Notification_Template FOREIGN KEY (NotificationTemplateId)
            REFERENCES dbo.NotificationTemplate (NotificationTemplateId) ON DELETE NO ACTION,
        CONSTRAINT CK_Notification_Channel CHECK (Channel IN ('EMAIL','WHATSAPP')),
        CONSTRAINT CK_Notification_Status CHECK (Status IN ('PENDING','SENT','DELIVERED','ERROR'))
    );
    CREATE INDEX IX_Notification_ReservationId_CreatedAt
        ON dbo.Notification (ReservationId, CreatedAt DESC);
    CREATE INDEX IX_Notification_Status_CreatedAt
        ON dbo.Notification (Status, CreatedAt);
    CREATE INDEX IX_Notification_NotificationTemplateId
        ON dbo.Notification (NotificationTemplateId);
END
GO

-- 6.3 AuditLog (append-only)
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AuditLog' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.AuditLog (
        AuditLogId      UNIQUEIDENTIFIER  NOT NULL,
        UserId          UNIQUEIDENTIFIER  NULL,
        CompanyId       UNIQUEIDENTIFIER  NULL,
        BranchId        UNIQUEIDENTIFIER  NULL,
        OccurredAt      DATETIME2         NOT NULL,
        Action          NVARCHAR(100)     NOT NULL,
        EntityName      NVARCHAR(100)     NOT NULL,
        RecordId        NVARCHAR(100)     NOT NULL,
        PreviousValues  NVARCHAR(MAX)     NULL,
        NewValues       NVARCHAR(MAX)     NULL,
        IpAddress       NVARCHAR(45)      NULL,
        UserAgent       NVARCHAR(500)     NULL,
        CorrelationId   UNIQUEIDENTIFIER  NOT NULL,
        ActorType       NVARCHAR(20)      NOT NULL,
        CreatedAt       DATETIME2         NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy       UNIQUEIDENTIFIER  NULL,
        UpdatedAt       DATETIME2         NULL,  -- siempre NULL (append-only)
        UpdatedBy       UNIQUEIDENTIFIER  NULL,  -- siempre NULL (append-only)
        CONSTRAINT PK_AuditLog PRIMARY KEY (AuditLogId),
        CONSTRAINT FK_AuditLog_User FOREIGN KEY (UserId)
            REFERENCES dbo.[User] (UserId) ON DELETE NO ACTION,
        CONSTRAINT FK_AuditLog_Company FOREIGN KEY (CompanyId)
            REFERENCES dbo.Company (CompanyId) ON DELETE NO ACTION,
        CONSTRAINT FK_AuditLog_Branch FOREIGN KEY (BranchId)
            REFERENCES dbo.Branch (BranchId) ON DELETE NO ACTION,
        CONSTRAINT CK_AuditLog_ActorType CHECK (ActorType IN ('USER','SYSTEM','INTEGRATION'))
    );
    CREATE INDEX IX_AuditLog_CompanyId_OccurredAt
        ON dbo.AuditLog (CompanyId, OccurredAt DESC);
    CREATE INDEX IX_AuditLog_UserId_OccurredAt
        ON dbo.AuditLog (UserId, OccurredAt DESC);
    CREATE INDEX IX_AuditLog_BranchId_OccurredAt
        ON dbo.AuditLog (BranchId, OccurredAt DESC);
    CREATE INDEX IX_AuditLog_EntityName_RecordId
        ON dbo.AuditLog (EntityName, RecordId);
    CREATE INDEX IX_AuditLog_CorrelationId
        ON dbo.AuditLog (CorrelationId);
    CREATE INDEX IX_AuditLog_OccurredAt
        ON dbo.AuditLog (OccurredAt);
END
GO

-- 6.4 FileAttachment (polimórfica)
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'FileAttachment' AND schema_id = SCHEMA_ID('dbo'))
BEGIN
    CREATE TABLE dbo.FileAttachment (
        FileAttachmentId UNIQUEIDENTIFIER NOT NULL,
        ReservationId    UNIQUEIDENTIFIER NULL,
        CompanyId        UNIQUEIDENTIFIER NULL,
        TourId           UNIQUEIDENTIFIER NULL,
        ParticipantId    UNIQUEIDENTIFIER NULL,
        FileName         NVARCHAR(255)    NOT NULL,
        StoragePath      NVARCHAR(1000)   NOT NULL,
        MimeType         NVARCHAR(100)    NOT NULL,
        FileSize         BIGINT           NOT NULL,
        UploadedAt       DATETIME2        NOT NULL,
        UploadedBy       UNIQUEIDENTIFIER NOT NULL,
        CreatedAt        DATETIME2        NOT NULL DEFAULT SYSUTCDATETIME(),
        CreatedBy        UNIQUEIDENTIFIER NOT NULL,
        UpdatedAt        DATETIME2        NULL,
        UpdatedBy        UNIQUEIDENTIFIER NULL,
        DeletedAt        DATETIME2        NULL,
        DeletedBy        UNIQUEIDENTIFIER NULL,
        CONSTRAINT PK_FileAttachment PRIMARY KEY (FileAttachmentId),
        CONSTRAINT FK_FA_Reservation FOREIGN KEY (ReservationId)
            REFERENCES dbo.Reservation (ReservationId) ON DELETE NO ACTION,
        CONSTRAINT FK_FA_Company FOREIGN KEY (CompanyId)
            REFERENCES dbo.Company (CompanyId) ON DELETE NO ACTION,
        CONSTRAINT FK_FA_Tour FOREIGN KEY (TourId)
            REFERENCES dbo.Tour (TourId) ON DELETE NO ACTION,
        CONSTRAINT FK_FA_Participant FOREIGN KEY (ParticipantId)
            REFERENCES dbo.Participant (ParticipantId) ON DELETE NO ACTION,
        CONSTRAINT FK_FA_UploadedBy FOREIGN KEY (UploadedBy)
            REFERENCES dbo.[User] (UserId) ON DELETE NO ACTION,
        CONSTRAINT UX_FA_StoragePath UNIQUE (StoragePath),
        CONSTRAINT CK_FA_ExactlyOneOwner CHECK (
            (CASE WHEN ReservationId IS NOT NULL THEN 1 ELSE 0 END +
             CASE WHEN CompanyId IS NOT NULL THEN 1 ELSE 0 END +
             CASE WHEN TourId IS NOT NULL THEN 1 ELSE 0 END +
             CASE WHEN ParticipantId IS NOT NULL THEN 1 ELSE 0 END) = 1
        ),
        CONSTRAINT CK_FA_FileSize CHECK (FileSize > 0)
    );
    CREATE INDEX IX_FA_ReservationId
        ON dbo.FileAttachment (ReservationId)
        WHERE ReservationId IS NOT NULL;
    CREATE INDEX IX_FA_CompanyId
        ON dbo.FileAttachment (CompanyId)
        WHERE CompanyId IS NOT NULL;
    CREATE INDEX IX_FA_TourId
        ON dbo.FileAttachment (TourId)
        WHERE TourId IS NOT NULL;
    CREATE INDEX IX_FA_ParticipantId
        ON dbo.FileAttachment (ParticipantId)
        WHERE ParticipantId IS NOT NULL;
    CREATE INDEX IX_FA_UploadedBy_UploadedAt
        ON dbo.FileAttachment (UploadedBy, UploadedAt DESC);
END
GO